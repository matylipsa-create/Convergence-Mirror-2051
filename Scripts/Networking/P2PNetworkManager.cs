using System;
using System.Collections.Generic;
using Godot;
using Sinerys.Systems;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Core.Resilience;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class P2PNetworkManager : Node
{
	// TODO before online launch: add matchmaking/NAT traversal and validate disconnect recovery with production sessions.
	public const int DefaultPort = 7777;
	private const int SnapshotIntervalMs = 50;
	private const int MaximumCampaignStateBytes = 64 * 1024;
	private const int MaximumProtocolMessageBytes = 64 * 1024;
	private const float MinimumProtocolMessageIntervalSeconds = 0.1f;
	private const float MaximumValidatedSpeed = 60.0f;
	private const float PositionTolerance = 3.0f;
	public const int HostMaximumClients = 16;

	[Signal]
	public delegate void ConnectionStateChangedEventHandler(bool connected);

	[Signal]
	public delegate void PeerJoinedEventHandler(long peerId);

	[Signal]
	public delegate void PeerLeftEventHandler(long peerId);

	[Signal]
	public delegate void PlayerStateReceivedEventHandler(
		long peerId, Vector3 position, float yaw, uint sequence);

	[Signal]
	public delegate void NetworkErrorEventHandler(string message);

	[Signal]
	public delegate void NetworkCleanedEventHandler();

	[Signal]
	public delegate void ModeEventReceivedEventHandler(string payloadJson);

	[Signal]
	public delegate void ProtocolMessageReceivedEventHandler(string payloadJson, long senderPeerId);

	[Signal]
	public delegate void AuthoritativeHitEventHandler(long shooterPeerId, Vector3 hitPosition);

	[Export]
	public PackedScene? RemotePlayerScene { get; set; }

	[Export]
	public NodePath RemotePlayersPath { get; set; } = new("../NetworkPlayers");

	private static readonly Dictionary<long, Vector3> LastAcceptedPositions = new();
	private static readonly Dictionary<long, float> LastAcceptedGameTimes = new();
	private static readonly Dictionary<long, uint> LastSequences = new();
	private static P2PNetworkManager? _instance;

	private ENetMultiplayerPeer? _enetPeer;
	private Node3D? _localPlayer;
	private Node3D? _remotePlayersParent;
	private float _snapshotTimer;
	private float _localPlayerLookupRemaining;
	private uint _localSequence;
	private Vector3 _pendingPlayerSnapshotPosition;
	private float _pendingPlayerSnapshotYaw;
	private uint _pendingPlayerSnapshotSequence;
	private Action? _pendingPlayerSnapshotSend;
	private bool _localAuthorityAssigned;
	private bool _connectedToServer;
	private readonly Dictionary<long, RemotePlayerAvatar> _remotePlayers = new();
	private readonly Dictionary<long, float> _lastShotGameTimes = new();
	private readonly Dictionary<long, float> _lastProtocolMessageTimes = new();
	private readonly RpcRejectionTracker _rejectionTracker = new();
	private readonly CircuitBreaker _rpcCircuitBreaker = new("p2p-rpc-send");
	private bool _rpcCircuitOpenReported;

	public static P2PNetworkManager? Instance => _instance;
	public bool IsHost => IsNetworkActive && Multiplayer.IsServer();
	public bool IsNetworkActive => Multiplayer.MultiplayerPeer is ENetMultiplayerPeer;
	public bool IsProtocolTransportReady => IsNetworkActive &&
		(IsHost ? Multiplayer.GetPeers().Length > 0 : _connectedToServer);

	public override void _EnterTree()
	{
		if (_instance is not null && _instance != this)
		{
			throw new InvalidOperationException("Only one P2PNetworkManager may be active.");
		}

		_instance = this;
	}

	public override void _Ready()
	{
		_remotePlayersParent = GetNodeOrNull<Node3D>(RemotePlayersPath);
		_pendingPlayerSnapshotSend = SendPendingPlayerSnapshot;
		Multiplayer.PeerConnected += OnPeerConnected;
		Multiplayer.PeerDisconnected += OnPeerDisconnected;
		Multiplayer.ConnectedToServer += OnConnectedToServer;
		Multiplayer.ConnectionFailed += OnConnectionFailed;
		Multiplayer.ServerDisconnected += OnServerDisconnected;
	}

	public override void _ExitTree()
	{
		if (Multiplayer is not null &&
			(IsNetworkActive || _enetPeer is not null || Multiplayer.HasMultiplayerPeer()))
		{
			DisconnectPeer();
		}

		if (Multiplayer is not null)
		{
			Multiplayer.PeerConnected -= OnPeerConnected;
			Multiplayer.PeerDisconnected -= OnPeerDisconnected;
			Multiplayer.ConnectedToServer -= OnConnectedToServer;
			Multiplayer.ConnectionFailed -= OnConnectionFailed;
			Multiplayer.ServerDisconnected -= OnServerDisconnected;
		}

		if (_instance == this)
		{
			_instance = null;
		}

		LastAcceptedPositions.Clear();
		LastAcceptedGameTimes.Clear();
		LastSequences.Clear();
		_lastShotGameTimes.Clear();
		_lastProtocolMessageTimes.Clear();
		_rejectionTracker.Clear();
		_remotePlayers.Clear();
		_localAuthorityAssigned = false;
	}

	public Error StartHost(int port = DefaultPort, int maximumClients = HostMaximumClients)
	{
		if (IsNetworkActive)
		{
			return Error.AlreadyInUse;
		}

		_enetPeer = new ENetMultiplayerPeer();
		// Sixteen client slots cover four teams of four, with the host as an extra participant.
		Error result = _enetPeer.CreateServer(
			port, Mathf.Clamp(maximumClients, 1, HostMaximumClients));
		if (result != Error.Ok)
		{
			_enetPeer.Close();
			_enetPeer = null;
			EmitSignal(SignalName.NetworkError, $"Unable to host ENet on port {port}: {result}.");
			return result;
		}

		Multiplayer.MultiplayerPeer = _enetPeer;
		EmitSignal(SignalName.ConnectionStateChanged, true);
		return Error.Ok;
	}

	public Error JoinHost(string address, int port = DefaultPort)
	{
		if (string.IsNullOrWhiteSpace(address))
		{
			throw new ArgumentException("Host address cannot be empty.", nameof(address));
		}

		if (IsNetworkActive)
		{
			return Error.AlreadyInUse;
		}

		_enetPeer = new ENetMultiplayerPeer();
		Error result = _enetPeer.CreateClient(address, port);
		if (result != Error.Ok)
		{
			_enetPeer.Close();
			_enetPeer = null;
			EmitSignal(SignalName.NetworkError, $"Unable to connect to {address}:{port}: {result}.");
			return result;
		}

		Multiplayer.MultiplayerPeer = _enetPeer;
		return Error.Ok;
	}

	public void DisconnectPeer()
	{
		CloseAndClearNetworkState();
		EmitSignal(SignalName.ConnectionStateChanged, false);
		EmitSignal(SignalName.NetworkCleaned);
	}

	public void RequestHitscanFire(Vector3 origin, Vector3 direction)
	{
		if (!IsNetworkActive)
		{
			return;
		}

		if (Multiplayer.IsServer())
		{
			ResolveHitscan(Multiplayer.GetUniqueId(), origin, direction, 24.0f, 90.0f);
			return;
		}

		TrySendRpc(
			() => RpcId(1, MethodName.RequestHitscanRpc, Multiplayer.GetUniqueId(), origin, direction),
			"hitscan request");
	}

	public override void _Process(double delta)
	{
		if (!IsNetworkActive)
		{
			return;
		}

		if (_localPlayer is null || !GodotObject.IsInstanceValid(_localPlayer))
		{
			_localPlayerLookupRemaining -= (float)delta;
			if (_localPlayerLookupRemaining <= 0.0f)
			{
				_localPlayer = GetTree().GetFirstNodeInGroup("Player") as Node3D;
				_localPlayerLookupRemaining = 0.1f;
			}
		}

		if (_localPlayer is null)
		{
			return;
		}

		if (!_localAuthorityAssigned)
		{
			_localPlayer.SetMultiplayerAuthority(Multiplayer.GetUniqueId(), recursive: true);
			_localAuthorityAssigned = true;
			if (!Multiplayer.IsServer())
			{
				SpawnRemotePlayer(1);
			}
		}

		_snapshotTimer += (float)delta;
		if (_snapshotTimer < SnapshotIntervalMs / 1000.0f)
		{
			return;
		}

		_snapshotTimer %= SnapshotIntervalMs / 1000.0f;
		uint sequence = ++_localSequence;
		Vector3 position = _localPlayer.GlobalPosition;
		float yaw = _localPlayer.GlobalRotation.Y;

		if (Multiplayer.IsServer())
		{
			BroadcastPlayerState(Multiplayer.GetUniqueId(), position, yaw, sequence);
		}
		else
		{
			_pendingPlayerSnapshotPosition = position;
			_pendingPlayerSnapshotYaw = yaw;
			_pendingPlayerSnapshotSequence = sequence;
			Action send = _pendingPlayerSnapshotSend
				?? throw new InvalidOperationException("Player snapshot sender is not initialized.");
			TrySendRpc(send, "player snapshot");
		}
	}

	private void SendPendingPlayerSnapshot() =>
		RpcId(
			1,
			MethodName.SubmitPlayerStateRpc,
			Multiplayer.GetUniqueId(),
			_pendingPlayerSnapshotPosition,
			_pendingPlayerSnapshotYaw,
			_pendingPlayerSnapshotSequence);

	[Rpc(
		MultiplayerApi.RpcMode.AnyPeer,
		CallLocal = false,
		TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered,
		TransferChannel = 1)]
	private void SubmitPlayerStateRpc(long claimedPeerId, Vector3 position, float yaw, uint sequence)
	{
		if (!Multiplayer.IsServer())
		{
			return;
		}

		long senderId = Multiplayer.GetRemoteSenderId();
		if (senderId <= 1)
		{
			return;
		}

		if (!NetworkValueValidation.IsFinite(position) ||
			!NetworkValueValidation.IsFinite(yaw))
		{
			RegisterRejectedRpc(senderId);
			return;
		}

		if (senderId != claimedPeerId)
		{
			return;
		}

		if (LastSequences.TryGetValue(senderId, out uint lastSequence) &&
			sequence <= lastSequence)
		{
			return;
		}

		float now = GetGameTimeSeconds();
		if (LastAcceptedPositions.TryGetValue(senderId, out Vector3 lastPosition) &&
			LastAcceptedGameTimes.TryGetValue(senderId, out float lastGameTime))
		{
			float elapsed = Mathf.Max(now - lastGameTime, 0.01f);
			float maximumDistance = MaximumValidatedSpeed * elapsed + PositionTolerance;
			if (position.DistanceSquaredTo(lastPosition) > maximumDistance * maximumDistance)
			{
				return;
			}
		}

		LastSequences[senderId] = sequence;
		LastAcceptedPositions[senderId] = position;
		LastAcceptedGameTimes[senderId] = now;
		BroadcastPlayerState(senderId, position, yaw, sequence);
	}

	[Rpc(
		MultiplayerApi.RpcMode.AnyPeer,
		CallLocal = false,
		TransferMode = MultiplayerPeer.TransferModeEnum.Reliable,
		TransferChannel = 2)]
	private void RequestHitscanRpc(
		long claimedPeerId, Vector3 claimedOrigin, Vector3 direction)
	{
		long senderId = Multiplayer.GetRemoteSenderId();
		if (!Multiplayer.IsServer() || senderId <= 1)
		{
			return;
		}

		if (!NetworkValueValidation.IsFinite(claimedOrigin) ||
			!NetworkValueValidation.IsFinite(direction))
		{
			RegisterRejectedRpc(senderId);
			return;
		}

		if (senderId != claimedPeerId)
		{
			return;
		}

		if (
			direction.LengthSquared() < 0.9f || direction.LengthSquared() > 1.1f)
		{
			return;
		}

		if (!_remotePlayers.TryGetValue(senderId, out RemotePlayerAvatar? avatar) ||
			!GodotObject.IsInstanceValid(avatar) ||
			avatar.GlobalPosition.DistanceSquaredTo(claimedOrigin) > 16.0f)
		{
			return;
		}

		Vector3 authoritativeOrigin = avatar.GlobalPosition + Vector3.Up * 1.6f;
		ResolveHitscan(senderId, authoritativeOrigin, direction, 24.0f, 90.0f);
	}

	[Rpc(
		MultiplayerApi.RpcMode.Authority,
		CallLocal = true,
		TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered,
		TransferChannel = 1)]
	private void ReceivePlayerStateRpc(long peerId, Vector3 position, float yaw, uint sequence)
	{
		if (!NetworkValueValidation.IsFinite(position) ||
			!NetworkValueValidation.IsFinite(yaw))
		{
			RegisterRejectedRpc(Multiplayer.GetRemoteSenderId());
			return;
		}

		if (peerId != Multiplayer.GetUniqueId())
		{
			SpawnRemotePlayer(peerId);
			ApplyRemotePlayerState(peerId, position, yaw);
		}

		EmitSignal(SignalName.PlayerStateReceived, peerId, position, yaw, sequence);
	}

	private void BroadcastPlayerState(long peerId, Vector3 position, float yaw, uint sequence)
	{
		TrySendRpc(
			() => Rpc(MethodName.ReceivePlayerStateRpc, peerId, position, yaw, sequence),
			"player state broadcast");
	}

	private void ResolveHitscan(long shooterPeerId, Vector3 origin, Vector3 direction, float damage, float range)
	{
		float now = GetGameTimeSeconds();
		if (_lastShotGameTimes.TryGetValue(shooterPeerId, out float previousShot) &&
			now - previousShot < 0.08f)
		{
			return;
		}

		_lastShotGameTimes[shooterPeerId] = now;
		Vector3 normalizedDirection = direction.Normalized();
		PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
			origin, origin + normalizedDirection * range);
		query.CollideWithAreas = true;

		Godot.Collections.Dictionary result =
			GetViewport().World3D.DirectSpaceState.IntersectRay(query);
		if (result.TryGetValue("collider", out Variant colliderVariant) &&
			colliderVariant.AsGodotObject() is Node collider)
		{
			Node3D? source = ResolveHitscanSource(
				shooterPeerId,
				Multiplayer.GetUniqueId(),
				_localPlayer,
				_remotePlayers);
			CombatDamageReceiverDispatcher.Dispatch(
				collider,
				new CombatDamageContext(damage, CombatDamageTypes.Physical, source));

			if (result.TryGetValue("position", out Variant positionVariant))
			{
				EmitSignal(SignalName.AuthoritativeHit, shooterPeerId, positionVariant.AsVector3());
			}
		}
	}

	internal static Node3D? ResolveHitscanSource(
		long shooterPeerId,
		long localPeerId,
		Node3D? localPlayer,
		IReadOnlyDictionary<long, RemotePlayerAvatar> remotePlayers)
	{
		if (shooterPeerId == localPeerId)
		{
			return localPlayer is not null && GodotObject.IsInstanceValid(localPlayer)
				? localPlayer
				: null;
		}

		return remotePlayers.TryGetValue(shooterPeerId, out RemotePlayerAvatar? avatar) &&
			GodotObject.IsInstanceValid(avatar)
			? avatar
			: null;
	}

	private void OnPeerConnected(long peerId)
	{
		SpawnRemotePlayer(peerId);
		CampaignDirector? campaign = CampaignDirector.Instance;
		if (IsHost && campaign is not null)
		{
			SendCampaignState(peerId, campaign.ExportStateJson());
		}

		EmitSignal(SignalName.PeerJoined, peerId);
	}

	private void OnPeerDisconnected(long peerId)
	{
		LastAcceptedPositions.Remove(peerId);
		LastAcceptedGameTimes.Remove(peerId);
		LastSequences.Remove(peerId);
		_lastShotGameTimes.Remove(peerId);
		_lastProtocolMessageTimes.Remove(peerId);
		_rejectionTracker.RemovePeer(peerId);
		if (_remotePlayers.Remove(peerId, out RemotePlayerAvatar? avatar) &&
			GodotObject.IsInstanceValid(avatar))
		{
			avatar.QueueFree();
		}

		EmitSignal(SignalName.PeerLeft, peerId);
	}

	private void OnConnectedToServer()
	{
		_connectedToServer = true;
		EmitSignal(SignalName.ConnectionStateChanged, true);
	}

	private void OnConnectionFailed()
	{
		_connectedToServer = false;
		EmitSignal(SignalName.ConnectionStateChanged, false);
		EmitSignal(SignalName.NetworkError, "Connection to the host failed.");
		CloseAndClearNetworkState();
		EmitSignal(SignalName.NetworkCleaned);
	}

	private void OnServerDisconnected()
	{
		_connectedToServer = false;
		EmitSignal(SignalName.ConnectionStateChanged, false);
		EmitSignal(SignalName.NetworkError, "Disconnected from the host.");
		CloseAndClearNetworkState();
		EmitSignal(SignalName.NetworkCleaned);
	}

	private void CloseAndClearNetworkState()
	{
		if (IsNetworkActive)
		{
			Multiplayer.MultiplayerPeer.Close();
			Multiplayer.MultiplayerPeer = null;
		}
		else if (_enetPeer is not null)
		{
			_enetPeer.Close();
			Multiplayer.MultiplayerPeer = null;
		}
		else if (Multiplayer.HasMultiplayerPeer())
		{
			Multiplayer.MultiplayerPeer = null;
		}

		_enetPeer = null;
		_connectedToServer = false;
		_localAuthorityAssigned = false;
		_snapshotTimer = 0.0f;
		_localSequence = 0;
		LastAcceptedPositions.Clear();
		LastAcceptedGameTimes.Clear();
		LastSequences.Clear();
		_lastShotGameTimes.Clear();
		_lastProtocolMessageTimes.Clear();
		_rejectionTracker.Clear();
		ClearRemotePlayers();
	}

	private void RegisterRejectedRpc(long peerId)
	{
		if (!_rejectionTracker.RecordRejection(peerId, GetGameTimeSeconds()) ||
			!Multiplayer.IsServer() ||
			!IsNetworkActive)
		{
			return;
		}

		Multiplayer.MultiplayerPeer.DisconnectPeer((int)peerId);
	}

	private float GetGameTimeSeconds()
	{
		return GetNode<TimeManager>("/root/TimeManager").GetGameTime();
	}

	public Error BroadcastCampaignState(string stateJson)
	{
		if (!IsNetworkActive || !Multiplayer.IsServer())
		{
			return Error.Unauthorized;
		}

		if (System.Text.Encoding.UTF8.GetByteCount(stateJson) > MaximumCampaignStateBytes)
		{
			return Error.InvalidParameter;
		}

		return TrySendRpc(() => Rpc(MethodName.ReceiveCampaignStateRpc, stateJson), "campaign snapshot")
			? Error.Ok
			: Error.Failed;
	}

	public Error BroadcastModeEventJson(string payloadJson)
	{
		if (!IsNetworkActive || !Multiplayer.IsServer())
			return Error.Unauthorized;
		if (System.Text.Encoding.UTF8.GetByteCount(payloadJson) > MaximumCampaignStateBytes)
			return Error.InvalidParameter;

		try
		{
			ModeEventPayload payload = GamePayloadJson.Deserialize<ModeEventPayload>(payloadJson);
			payload.Validate();
		}
		catch (System.Text.Json.JsonException)
		{
			return Error.InvalidData;
		}
		catch (ArgumentException)
		{
			return Error.InvalidData;
		}

		return TrySendRpc(
			() => Rpc(MethodName.ReceiveModeEventRpc, payloadJson),
			"mode event") ? Error.Ok : Error.Failed;
	}

	public Error SendProtocolMessageJson(string payloadJson)
	{
		if (!IsValidProtocolMessageJson(payloadJson))
			return Error.InvalidData;
		if (!IsProtocolTransportReady)
			return Error.Unavailable;

		if (IsHost)
			return BroadcastProtocolMessageJson(payloadJson);

		return TrySendRpc(
			() => RpcId(
				1,
				MethodName.SubmitProtocolMessageRpc,
				payloadJson),
			"protocol message submission")
			? Error.Ok
			: Error.Failed;
	}

	public Error BroadcastProtocolMessageJson(string payloadJson)
	{
		if (!IsHost)
			return Error.Unauthorized;
		if (!IsProtocolTransportReady)
			return Error.Unavailable;
		if (!IsValidProtocolMessageJson(payloadJson))
			return Error.InvalidData;

		long senderPeerId = Multiplayer.GetUniqueId();
		if (!TrySendRpc(
			() => Rpc(
				MethodName.ReceiveProtocolMessageRpc,
				senderPeerId,
				payloadJson),
			"protocol message broadcast"))
		{
			return Error.Failed;
		}

		EmitSignal(SignalName.ProtocolMessageReceived, payloadJson, senderPeerId);
		return Error.Ok;
	}

	public static bool IsValidProtocolMessageJson(string? payloadJson)
	{
		if (string.IsNullOrWhiteSpace(payloadJson) ||
			System.Text.Encoding.UTF8.GetByteCount(payloadJson) > MaximumProtocolMessageBytes)
		{
			return false;
		}

		try
		{
			using System.Text.Json.JsonDocument document =
				System.Text.Json.JsonDocument.Parse(
					payloadJson,
					new System.Text.Json.JsonDocumentOptions { MaxDepth = 16 });
			System.Text.Json.JsonElement root = document.RootElement;
			if (root.ValueKind != System.Text.Json.JsonValueKind.Object ||
				!root.TryGetProperty("protocol", out System.Text.Json.JsonElement protocol) ||
				protocol.ValueKind != System.Text.Json.JsonValueKind.String ||
				string.IsNullOrWhiteSpace(protocol.GetString()) ||
				!root.TryGetProperty("messages", out System.Text.Json.JsonElement messages) ||
				messages.ValueKind != System.Text.Json.JsonValueKind.Array ||
				messages.GetArrayLength() is < 1 or > 4)
			{
				return false;
			}

			foreach (System.Text.Json.JsonElement message in messages.EnumerateArray())
			{
				if (message.ValueKind != System.Text.Json.JsonValueKind.Object)
					return false;
			}

			return true;
		}
		catch (System.Text.Json.JsonException)
		{
			return false;
		}
	}

	[Rpc(
		MultiplayerApi.RpcMode.AnyPeer,
		CallLocal = false,
		TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void SubmitProtocolMessageRpc(string payloadJson)
	{
		if (!Multiplayer.IsServer())
			return;

		long senderPeerId = Multiplayer.GetRemoteSenderId();
		if (senderPeerId <= 1)
			return;
		if (!IsValidProtocolMessageJson(payloadJson))
		{
			RegisterRejectedRpc(senderPeerId);
			return;
		}
		if (!TryAcceptProtocolMessage(senderPeerId))
		{
			RegisterRejectedRpc(senderPeerId);
			return;
		}

		if (TrySendRpc(
			() => Rpc(
				MethodName.ReceiveProtocolMessageRpc,
				senderPeerId,
				payloadJson),
			"protocol message relay"))
		{
			EmitSignal(SignalName.ProtocolMessageReceived, payloadJson, senderPeerId);
		}
	}

	private bool TryAcceptProtocolMessage(long senderPeerId)
	{
		float now = GetGameTimeSeconds();
		if (_lastProtocolMessageTimes.TryGetValue(senderPeerId, out float previousTime) &&
			now >= previousTime &&
			now - previousTime < MinimumProtocolMessageIntervalSeconds)
		{
			return false;
		}

		_lastProtocolMessageTimes[senderPeerId] = now;
		return true;
	}

	[Rpc(
		MultiplayerApi.RpcMode.Authority,
		CallLocal = false,
		TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void ReceiveProtocolMessageRpc(long senderPeerId, string payloadJson)
	{
		if (senderPeerId <= 0 || !IsValidProtocolMessageJson(payloadJson))
		{
			RegisterRejectedRpc(Multiplayer.GetRemoteSenderId());
			return;
		}

		EmitSignal(SignalName.ProtocolMessageReceived, payloadJson, senderPeerId);
	}

	private void SendCampaignState(long peerId, string stateJson)
	{
		if (System.Text.Encoding.UTF8.GetByteCount(stateJson) > MaximumCampaignStateBytes)
		{
			GD.PushError("Campaign state exceeds the multiplayer snapshot size limit.");
			return;
		}

		TrySendRpc(
			() => RpcId(peerId, MethodName.ReceiveCampaignStateRpc, stateJson),
			"campaign state delivery");
	}

	private bool TrySendRpc(Action send, string operation)
	{
		bool sent = _rpcCircuitBreaker.TryExecute(send, out Exception? failure);
		if (sent)
		{
			_rpcCircuitOpenReported = false;
			return true;
		}

		if (failure is not null)
		{
			GD.PushError($"[P2PNetworkManager] RPC send failed ({operation}): {failure.Message}");
			EmitSignal(SignalName.NetworkError, $"RPC send failed ({operation}): {failure.Message}");
		}
		else if (_rpcCircuitBreaker.State == CircuitState.Open && !_rpcCircuitOpenReported)
		{
			_rpcCircuitOpenReported = true;
			GD.PushWarning(
				$"[P2PNetworkManager] RPC circuit is open; suppressing sends for {_rpcCircuitBreaker.ResetTimeoutSeconds:0.##} seconds.");
		}

		return false;
	}

	[Rpc(
		MultiplayerApi.RpcMode.Authority,
		CallLocal = false,
		TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void ReceiveCampaignStateRpc(string stateJson)
	{
		if (System.Text.Encoding.UTF8.GetByteCount(stateJson) > MaximumCampaignStateBytes)
		{
			RegisterRejectedRpc(Multiplayer.GetRemoteSenderId());
			return;
		}

		CampaignDirector? campaign = CampaignDirector.Instance;
		if (campaign is null)
		{
			GD.PushError("Campaign state arrived before CampaignDirector initialized.");
			return;
		}

		campaign.ApplySynchronizedState(stateJson);
	}

	[Rpc(
		MultiplayerApi.RpcMode.Authority,
		CallLocal = false,
		TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
	private void ReceiveModeEventRpc(string payloadJson)
	{
		if (System.Text.Encoding.UTF8.GetByteCount(payloadJson) > MaximumCampaignStateBytes)
		{
			RegisterRejectedRpc(Multiplayer.GetRemoteSenderId());
			return;
		}

		try
		{
			ModeEventPayload payload = GamePayloadJson.Deserialize<ModeEventPayload>(payloadJson);
			payload.Validate();
			EmitSignal(SignalName.ModeEventReceived, GamePayloadJson.Serialize(payload));
		}
		catch (System.Text.Json.JsonException exception)
		{
			GD.PushError($"[P2PNetworkManager] Rejected malformed mode event JSON: {exception.Message}");
			RegisterRejectedRpc(Multiplayer.GetRemoteSenderId());
		}
		catch (ArgumentException exception)
		{
			GD.PushError($"[P2PNetworkManager] Rejected invalid mode event payload: {exception.Message}");
			RegisterRejectedRpc(Multiplayer.GetRemoteSenderId());
		}
	}

	private void SpawnRemotePlayer(long peerId)
	{
		if (_remotePlayers.ContainsKey(peerId) ||
			_remotePlayersParent is null ||
			RemotePlayerScene is null ||
			peerId == Multiplayer.GetUniqueId() ||
			!GodotObject.IsInstanceValid(_remotePlayersParent))
		{
			return;
		}

		if (RemotePlayerScene.Instantiate() is not RemotePlayerAvatar avatar)
		{
			GD.PushError("RemotePlayerScene root must use RemotePlayerAvatar.");
			return;
		}

		avatar.Name = $"Peer_{peerId}";
		_remotePlayersParent.AddChild(avatar);
		avatar.SetMultiplayerAuthority((int)peerId, recursive: true);
		_remotePlayers.Add(peerId, avatar);
		if (Multiplayer.IsServer())
		{
			LastAcceptedPositions[peerId] = avatar.GlobalPosition;
			LastAcceptedGameTimes[peerId] = GetGameTimeSeconds();
		}
	}

	private void ApplyRemotePlayerState(long peerId, Vector3 position, float yaw)
	{
		if (_remotePlayers.TryGetValue(peerId, out RemotePlayerAvatar? avatar) &&
			GodotObject.IsInstanceValid(avatar))
		{
			avatar.SetNetworkTarget(position, yaw);
		}
	}

	private void ClearRemotePlayers()
	{
		foreach (RemotePlayerAvatar avatar in _remotePlayers.Values)
		{
			if (GodotObject.IsInstanceValid(avatar))
			{
				avatar.QueueFree();
			}
		}

		_remotePlayers.Clear();
	}
}
