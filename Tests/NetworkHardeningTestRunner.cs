using System;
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
        RunTest("Host capacity is limited to 16 clients", TestSixteenClientCapacity);
        RunTest("Disconnect cleanup permits a host retry", TestReconnectAfterCleanup);
        RunTest("100 corrupt RPCs cross the rejection threshold", TestCorruptRpcThreshold);

        GD.Print($"Network hardening tests: {5 - _failures}/5 passed.");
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
        manager.QueueFree();
    }

    private void TestCorruptRpcThreshold()
    {
        RpcRejectionTracker tracker = new();
        int thresholdCrossedAt = 0;
        for (int i = 1; i <= 100; i++)
        {
            ulong timestamp = 1000 + (ulong)i;
            if (tracker.RecordRejection(7, timestamp))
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
            windowTracker.RecordRejection(8, 1000);
        }

        Assert(
            !windowTracker.RecordRejection(8, 11_001),
            "Rejections older than the 10-second window were not discarded.");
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
