using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class P2PNetworkManager : Node
{
    private const int SnapshotIntervalMs = 50;
    private const float MaximumValidatedSpeed = 60.0f;
    private const float PositionTolerance = 3.0f;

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
    public delegate void AuthoritativeHitEventHandler(long shooterPeerId, Vector3 hitPosition);

    [Export]
    public PackedScene? RemotePlayerScene { get; set; }

    [Export]
    public NodePath RemotePlayersPath { get; set; } = new("../NetworkPlayers");

    private static readonly Dictionary<long, Vector3> LastAcceptedPositions = new();
    private static readonly Dictionary<long, ulong> LastAcceptedTicks = new();
    private static readonly Dictionary<long, uint> LastSequences = new();
    private static P2PNetworkManager? _instance;

    private ENetMultiplayerPeer? _enetPeer;
    private Node3D? _localPlayer;
    private Node3D? _remotePlayersParent;
    private float _snapshotTimer;
    private uint _localSequence;
    private bool _localAuthorityAssigned;
    private readonly Dictionary<long, RemotePlayerAvatar> _remotePlayers = new();
    private readonly Dictionary<long, ulong> _lastShotTicks = new();

    public static P2PNetworkManager? Instance => _instance;
    public bool IsHost => Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer();
    public bool IsNetworkActive => Multiplayer.HasMultiplayerPeer();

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
        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;
    }

    public override void _ExitTree()
    {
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
        LastAcceptedTicks.Clear();
        LastSequences.Clear();
        _lastShotTicks.Clear();
        _remotePlayers.Clear();
        _localAuthorityAssigned = false;
    }

    public Error StartHost(int port = 7777, int maximumClients = 8)
    {
        if (Multiplayer.HasMultiplayerPeer())
        {
            return Error.AlreadyInUse;
        }

        _enetPeer = new ENetMultiplayerPeer();
        Error result = _enetPeer.CreateServer(port, Mathf.Clamp(maximumClients, 1, 64));
        if (result != Error.Ok)
        {
            _enetPeer = null;
            EmitSignal(SignalName.NetworkError, $"Unable to host ENet on port {port}: {result}.");
            return result;
        }

        Multiplayer.MultiplayerPeer = _enetPeer;
        EmitSignal(SignalName.ConnectionStateChanged, true);
        return Error.Ok;
    }

    public Error JoinHost(string address, int port = 7777)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            throw new ArgumentException("Host address cannot be empty.", nameof(address));
        }

        if (Multiplayer.HasMultiplayerPeer())
        {
            return Error.AlreadyInUse;
        }

        _enetPeer = new ENetMultiplayerPeer();
        Error result = _enetPeer.CreateClient(address, port);
        if (result != Error.Ok)
        {
            _enetPeer = null;
            EmitSignal(SignalName.NetworkError, $"Unable to connect to {address}:{port}: {result}.");
            return result;
        }

        Multiplayer.MultiplayerPeer = _enetPeer;
        return Error.Ok;
    }

    public void DisconnectPeer()
    {
        if (Multiplayer.HasMultiplayerPeer())
        {
            Multiplayer.MultiplayerPeer.Close();
            Multiplayer.MultiplayerPeer = null;
        }

        _enetPeer = null;
        LastAcceptedPositions.Clear();
        LastAcceptedTicks.Clear();
        LastSequences.Clear();
        _lastShotTicks.Clear();
        _localAuthorityAssigned = false;
        ClearRemotePlayers();
        EmitSignal(SignalName.ConnectionStateChanged, false);
    }

    public void RequestHitscanFire(Vector3 origin, Vector3 direction)
    {
        if (!Multiplayer.HasMultiplayerPeer())
        {
            return;
        }

        if (Multiplayer.IsServer())
        {
            ResolveHitscan(Multiplayer.GetUniqueId(), origin, direction, 24.0f, 90.0f);
            return;
        }

        RpcId(1, MethodName.RequestHitscanRpc, Multiplayer.GetUniqueId(), origin, direction);
    }

    public override void _Process(double delta)
    {
        if (!Multiplayer.HasMultiplayerPeer())
        {
            return;
        }

        if (_localPlayer is null || !GodotObject.IsInstanceValid(_localPlayer))
        {
            _localPlayer = GetTree().GetFirstNodeInGroup("Player") as Node3D;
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
            RpcId(1, MethodName.SubmitPlayerStateRpc, Multiplayer.GetUniqueId(), position, yaw, sequence);
        }
    }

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
        if (senderId != claimedPeerId || senderId <= 1)
        {
            return;
        }

        if (LastSequences.TryGetValue(senderId, out uint lastSequence) &&
            sequence <= lastSequence)
        {
            return;
        }

        ulong now = Time.GetTicksMsec();
        if (LastAcceptedPositions.TryGetValue(senderId, out Vector3 lastPosition) &&
            LastAcceptedTicks.TryGetValue(senderId, out ulong lastTick))
        {
            float elapsed = Mathf.Max((now - lastTick) / 1000.0f, 0.01f);
            float maximumDistance = MaximumValidatedSpeed * elapsed + PositionTolerance;
            if (position.DistanceSquaredTo(lastPosition) > maximumDistance * maximumDistance)
            {
                return;
            }
        }

        LastSequences[senderId] = sequence;
        LastAcceptedPositions[senderId] = position;
        LastAcceptedTicks[senderId] = now;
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
        if (!Multiplayer.IsServer() || senderId != claimedPeerId || senderId <= 1 ||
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
        if (peerId != Multiplayer.GetUniqueId())
        {
            SpawnRemotePlayer(peerId);
            ApplyRemotePlayerState(peerId, position, yaw);
        }

        EmitSignal(SignalName.PlayerStateReceived, peerId, position, yaw, sequence);
    }

    private void BroadcastPlayerState(long peerId, Vector3 position, float yaw, uint sequence)
    {
        Rpc(MethodName.ReceivePlayerStateRpc, peerId, position, yaw, sequence);
    }

    private void ResolveHitscan(long shooterPeerId, Vector3 origin, Vector3 direction, float damage, float range)
    {
        ulong now = Time.GetTicksMsec();
        if (_lastShotTicks.TryGetValue(shooterPeerId, out ulong previousShot) &&
            now - previousShot < 80)
        {
            return;
        }

        _lastShotTicks[shooterPeerId] = now;
        Vector3 normalizedDirection = direction.Normalized();
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
            origin, origin + normalizedDirection * range);
        query.CollideWithAreas = true;

        Godot.Collections.Dictionary result =
            GetViewport().World3D.DirectSpaceState.IntersectRay(query);
        if (result.TryGetValue("collider", out Variant colliderVariant) &&
            colliderVariant.AsGodotObject() is Node collider)
        {
            Node? current = collider;
            while (current is not null)
            {
                if (current is IDamageReceiver receiver)
                {
                    receiver.ApplyDamage(damage);
                    break;
                }

                current = current.GetParent();
            }

            if (result.TryGetValue("position", out Variant positionVariant))
            {
                EmitSignal(SignalName.AuthoritativeHit, shooterPeerId, positionVariant.AsVector3());
            }
        }
    }

    private void OnPeerConnected(long peerId)
    {
        SpawnRemotePlayer(peerId);
        EmitSignal(SignalName.PeerJoined, peerId);
    }

    private void OnPeerDisconnected(long peerId)
    {
        LastAcceptedPositions.Remove(peerId);
        LastAcceptedTicks.Remove(peerId);
        LastSequences.Remove(peerId);
        _lastShotTicks.Remove(peerId);
        if (_remotePlayers.Remove(peerId, out RemotePlayerAvatar? avatar) &&
            GodotObject.IsInstanceValid(avatar))
        {
            avatar.QueueFree();
        }

        EmitSignal(SignalName.PeerLeft, peerId);
    }

    private void OnConnectedToServer()
    {
        EmitSignal(SignalName.ConnectionStateChanged, true);
    }

    private void OnConnectionFailed()
    {
        EmitSignal(SignalName.ConnectionStateChanged, false);
        EmitSignal(SignalName.NetworkError, "Connection to the host failed.");
        _enetPeer = null;
        _localAuthorityAssigned = false;
    }

    private void OnServerDisconnected()
    {
        EmitSignal(SignalName.ConnectionStateChanged, false);
        EmitSignal(SignalName.NetworkError, "Disconnected from the host.");
        _enetPeer = null;
        _localAuthorityAssigned = false;
        ClearRemotePlayers();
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
            LastAcceptedTicks[peerId] = Time.GetTicksMsec();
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
