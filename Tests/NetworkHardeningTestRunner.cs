using System;
using System.Collections.Generic;
using System.Reflection;
using Godot;

namespace ConquerOfDarkness;

public partial class NetworkHardeningTestRunner : Node
{
	private int _failures;
	private P2PNetworkManager? _manager;

	public override void _Ready()
	{
		RunTest("NaN vectors and quaternions are rejected", TestNaNValues);
		RunTest("Infinite vectors and quaternions are rejected", TestInfiniteValues);
		RunTest("Connection failure cleans the client transport", TestConnectionFailedCleanup);
		RunTest("Host capacity is limited to 16 clients", TestSixteenClientCapacity);
		RunTest(
			"Disconnect and manager teardown clean peers",
			TestReconnectAfterCleanup);
		RunTest("50 corrupt RPCs in 10 seconds cross the rejection threshold", TestCorruptRpcThreshold);
		RunTest("Hitscan source resolves local, remote, and missing peers", TestHitscanSourceResolution);

		GD.Print($"Network hardening tests: {7 - _failures}/7 passed.");
		GetTree().Quit(_failures == 0 ? 0 : 1);
	}

	private void TestNaNValues()
	{
		Vector3 vector = new(float.NaN, 0.0f, 0.0f);
		Quaternion quaternion = new(0.0f, float.NaN, 0.0f, 1.0f);
		Assert(!NetworkValueValidation.IsFinite(vector), "NaN vector was accepted.");
		Assert(!NetworkValueValidation.IsFinite(quaternion), "NaN quaternion was accepted.");
	}

	private void TestInfiniteValues()
	{
		Vector3 vector = new(0.0f, 0.0f, float.PositiveInfinity);
		Quaternion quaternion = new(0.0f, 0.0f, float.NegativeInfinity, 1.0f);
		Assert(!NetworkValueValidation.IsFinite(vector), "Infinite vector was accepted.");
		Assert(!NetworkValueValidation.IsFinite(quaternion), "Infinite quaternion was accepted.");
	}

	private void TestConnectionFailedCleanup()
	{
		P2PNetworkManager manager = new();
		AddChild(manager);

		bool? reportedConnectionState = null;
		string? reportedNetworkError = null;
		int cleanupSignals = 0;
		void OnConnectionStateChanged(bool connected) => reportedConnectionState = connected;
		void OnNetworkError(string message) => reportedNetworkError = message;
		void OnNetworkCleaned() => cleanupSignals++;

		manager.ConnectionStateChanged += OnConnectionStateChanged;
		manager.NetworkError += OnNetworkError;
		manager.NetworkCleaned += OnNetworkCleaned;
		try
		{
			Error joinResult = manager.JoinHost("127.0.0.1", GetTestPort(3));
			Assert(joinResult == Error.Ok, $"Client peer failed to initialize: {joinResult}.");
			Assert(manager.IsNetworkActive, "Client transport was not active before failure handling.");

			MethodInfo? failedHandler = typeof(P2PNetworkManager).GetMethod(
				"OnConnectionFailed",
				BindingFlags.Instance | BindingFlags.NonPublic);
			if (failedHandler is null)
			{
				throw new InvalidOperationException("Connection-failed callback was not found.");
			}

			failedHandler.Invoke(manager, null);
			Assert(
				!manager.IsNetworkActive && !manager.Multiplayer.HasMultiplayerPeer(),
				"Client transport remained active after connection failure.");
			Assert(reportedConnectionState == false, "ConnectionStateChanged(false) was not emitted.");
			Assert(
				reportedNetworkError == "Connection to the host failed.",
				"Connection failure did not emit the expected NetworkError.");
			Assert(cleanupSignals == 1, $"Expected one cleanup signal, got {cleanupSignals}.");
		}
		finally
		{
			manager.ConnectionStateChanged -= OnConnectionStateChanged;
			manager.NetworkError -= OnNetworkError;
			manager.NetworkCleaned -= OnNetworkCleaned;
			RemoveChild(manager);
			manager.Free();
		}
	}

	private void TestSixteenClientCapacity()
	{
		Assert(
			P2PNetworkManager.HostMaximumClients == 16,
			$"Host capacity must be 16, got {P2PNetworkManager.HostMaximumClients}.");

		_manager = new P2PNetworkManager();
		AddChild(_manager);
		int port = GetTestPort(1);
		Error result = _manager.StartHost(port, 16);
		Assert(result == Error.Ok, $"A 16-client host failed to start: {result}.");
		Assert(_manager.IsNetworkActive && _manager.IsHost, "The ENet host is not active.");
		_manager.DisconnectPeer();
	}

	private void TestReconnectAfterCleanup()
	{
		P2PNetworkManager manager = _manager ??
			throw new InvalidOperationException("Host manager was not created.");
		int cleanupSignals = 0;
		manager.NetworkCleaned += () => cleanupSignals++;
		int port = GetTestPort(2);

		Error firstStart = manager.StartHost(port);
		Assert(firstStart == Error.Ok, $"First host start failed with {firstStart}.");
		MethodInfo? disconnectedHandler = typeof(P2PNetworkManager).GetMethod(
			"OnServerDisconnected",
			BindingFlags.Instance | BindingFlags.NonPublic);
		if (disconnectedHandler is null)
		{
			throw new InvalidOperationException("Server-disconnect callback was not found.");
		}

		disconnectedHandler.Invoke(manager, null);
		Assert(!manager.IsNetworkActive, "Peer remained active after cleanup.");
		Assert(cleanupSignals == 1, $"Expected one cleanup signal, got {cleanupSignals}.");
		Assert(manager.StartHost(port) == Error.Ok, "Host could not restart on the same port.");
		manager.DisconnectPeer();
		Assert(cleanupSignals == 2, $"Expected two cleanup signals, got {cleanupSignals}.");
		Assert(manager.StartHost(port) == Error.Ok, "Host could not restart before teardown.");
		Assert(manager.IsNetworkActive && manager.IsHost, "Host was not active before teardown.");

		RemoveChild(manager);
		Assert(
			cleanupSignals == 3,
			$"Manager teardown did not clean the active peer; got {cleanupSignals} cleanup signals.");
		manager.Free();
		_manager = null;
	}

	private void TestCorruptRpcThreshold()
	{
		RpcRejectionTracker tracker = new();
		int thresholdCrossedAt = 0;
		for (int i = 1; i <= 100; i++)
		{
			float gameTimeSeconds = 1.0f + (i * 0.001f);
			if (tracker.RecordRejection(7, gameTimeSeconds))
			{
				thresholdCrossedAt = i;
				break;
			}
		}

		Assert(
			thresholdCrossedAt == RpcRejectionTracker.MaximumRejections,
			$"Expected disconnect threshold at 50 corrupt RPCs, got {thresholdCrossedAt}.");

		RpcRejectionTracker windowTracker = new();
		for (int i = 0; i < RpcRejectionTracker.MaximumRejections - 1; i++)
		{
			windowTracker.RecordRejection(8, 1.0f);
		}

		Assert(
			!windowTracker.RecordRejection(8, 11.001f),
			"Rejections older than the 10-second window were not discarded.");
	}

	private void TestHitscanSourceResolution()
	{
		var localPlayer = new Node3D();
		var remoteAvatar = new RemotePlayerAvatar();
		AddChild(localPlayer);
		AddChild(remoteAvatar);
		var remotePlayers = new Dictionary<long, RemotePlayerAvatar>
		{
			[2] = remoteAvatar
		};

		try
		{
			Assert(
				ReferenceEquals(
					P2PNetworkManager.ResolveHitscanSource(1, 1, localPlayer, remotePlayers),
					localPlayer),
				"The local shooter peer did not resolve to the local player node.");
			Assert(
				ReferenceEquals(
					P2PNetworkManager.ResolveHitscanSource(2, 1, localPlayer, remotePlayers),
					remoteAvatar),
				"The remote shooter peer did not resolve to its remote avatar.");
			Assert(
				P2PNetworkManager.ResolveHitscanSource(3, 1, localPlayer, remotePlayers) is null,
				"An unknown shooter peer unexpectedly resolved to a source node.");
			Assert(
				P2PNetworkManager.ResolveHitscanSource(1, 1, null, remotePlayers) is null,
				"A missing local player unexpectedly resolved to a source node.");
		}
		finally
		{
			localPlayer.QueueFree();
			remoteAvatar.QueueFree();
		}
	}

	private void RunTest(string name, Action test)
	{
		try
		{
			test();
			GD.Print($"PASS: {name}");
		}
		catch (Exception exception)
		{
			_failures++;
			GD.PushError($"FAIL: {name}: {exception.Message}");
		}
	}

	private static int GetTestPort(int offset)
	{
		return 30_000 + (int)(OS.GetProcessId() % 10_000) + offset;
	}

	private static void Assert(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException(message);
		}
	}
}
