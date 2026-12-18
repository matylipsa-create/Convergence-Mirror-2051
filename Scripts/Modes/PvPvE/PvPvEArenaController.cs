using System;
using System.Collections.Generic;
using Godot;
using ConquerOfDarkness;
using ConquerOfDarkness.Core;
using Convergence.Core;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Visuals.PointLineSystem;
using Sinerys.Vision.World;

namespace Sinerys.Vision.Modes.PvPvE;

public partial class PvPvEArenaController : Node3D
{
    public const int TeamCount = 4;
    public const int PlayersPerTeam = 4;
    public const float ArenaSize = 200.0f;
    public const float BaseBossHealthPerTeam = 2500.0f;
    private const float FallEliminationHeight = -25.0f;
    private const float MinibossSpawnInterval = 180.0f;
    private const float MinibossMaximumHealth = 1200.0f;

    private static readonly Color[] BiomeColors =
    {
        new(0.24f, 0.29f, 0.34f),
        new(0.66f, 0.48f, 0.24f),
        new(0.20f, 0.39f, 0.22f),
        new(0.27f, 0.38f, 0.48f)
    };

    private static readonly string[] BiomeNames =
    {
        "Urban",
        "Egyptian",
        "MutatedJungle",
        "CernComplex"
    };

    private readonly List<PointInstanceData> _points = new();
    private readonly List<LineInstanceData> _lines = new();
    private readonly MeshInstance3D[] _biomeFloors = new MeshInstance3D[TeamCount];
    private readonly bool[] _teamAlive = new bool[TeamCount];
    private readonly float[] _teamBossDamage = new float[TeamCount];
    private readonly float[] _teamMinibossDamage = new float[TeamCount];
    private readonly bool[] _coverIntact = new bool[16];
    private readonly Dictionary<long, int> _peerTeams = new();
    private P2PNetworkManager? _networkManager;
    private P2PSquadHostAggregator? _squadAggregator;
    private StandardMaterial3D? _bossMaterial;
    private Node3D? _minibossVisual;
    private PlayerController? _practicePlayer;
    private float _bossHealth;
    private float _minibossHealth;
    private float _minibossSpawnTimer;
    private int _aliveTeams;
    private int _minibossDefeatCount;
    private bool _minibossActive;
    private bool _matchRewarded;

    [Signal]
    public delegate void TeamAssignedEventHandler(long peerId, int teamIndex, int slotIndex);

    [Signal]
    public delegate void TeamEliminatedEventHandler(int teamIndex);

    [Signal]
    public delegate void MatchWonEventHandler(int teamIndex);

    [Signal]
    public delegate void BossHealthChangedEventHandler(float current, float maximum);

    [Signal]
    public delegate void BossDefeatedEventHandler(int winningTeamIndex);

    [Signal]
    public delegate void MinibossEventReceivedEventHandler(string payloadJson);

    [Signal]
    public delegate void CoverDestroyedEventHandler(int coverIndex);

    [Export]
    public bool SpawnPracticeBot { get; set; } = true;

    [Export]
    public PackedScene? PlayerScene { get; set; }

    [Export]
    public PackedScene? DuelBotScene { get; set; }

    public float BossHealth => _bossHealth;
    public float MaximumBossHealth { get; private set; }
    public int AliveTeamCount => _aliveTeams;
    public int GeometryPointCount => _points.Count;
    public int GeometryLineCount => _lines.Count;
    public int RegisteredPeerCount => _peerTeams.Count;
    public int CoverCount => _coverIntact.Length;
    public int MinibossZoneCount => TeamCount;

    public override void _Ready()
    {
        _networkManager = P2PNetworkManager.Instance;
        MatchWon -= OnMatchWon;
        MatchWon += OnMatchWon;
        BuildArena();
        BuildFloorAndBoss();
        BuildPointLineGeometry();
        InitializeTeamAssignments();
        SpawnOfflineDuelParticipants();
        PlayerCenteredTerrainVisual.Attach(this, _practicePlayer, _biomeFloors);
        if (_networkManager is not null)
        {
            _networkManager.ModeEventReceived -= OnModeEventReceived;
            _networkManager.ModeEventReceived += OnModeEventReceived;
        }
    }

    public override void _ExitTree()
    {
        MatchWon -= OnMatchWon;
        if (_practicePlayer is not null && GodotObject.IsInstanceValid(_practicePlayer))
            _practicePlayer.Died -= OnPracticePlayerDied;
        if (_networkManager is not null && GodotObject.IsInstanceValid(_networkManager))
        {
            _networkManager.PeerJoined -= OnPeerJoined;
            _networkManager.PeerLeft -= OnPeerLeft;
            _networkManager.ModeEventReceived -= OnModeEventReceived;
        }
        _networkManager = null;
    }

    public override void _Process(double delta)
    {
        _minibossSpawnTimer += (float)delta;
        if (_minibossSpawnTimer < MinibossSpawnInterval)
            return;

        P2PNetworkManager? network = _networkManager;
        if (network?.IsNetworkActive == true && !network.IsHost)
            return;

        _minibossSpawnTimer = 0.0f;
        SpawnMiniboss();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_practicePlayer is null ||
            !GodotObject.IsInstanceValid(_practicePlayer) ||
            _practicePlayer.IsDead ||
            _practicePlayer.GlobalPosition.Y > FallEliminationHeight)
        {
            return;
        }

        _practicePlayer.ApplyLethalFallDamage();
    }

    public static string GetBiomeName(int quadrantIndex)
    {
        ValidateTeamIndex(quadrantIndex);
        return BiomeNames[quadrantIndex];
    }

    public Vector3 GetSpawnPosition(int teamIndex, int playerSlot)
    {
        ValidateTeamIndex(teamIndex);
        if (playerSlot < 0 || playerSlot >= PlayersPerTeam)
            throw new ArgumentOutOfRangeException(nameof(playerSlot));

        float signX = (teamIndex is 0 or 3) ? -1.0f : 1.0f;
        float signZ = (teamIndex is 0 or 1) ? -1.0f : 1.0f;
        Vector2 slotOffset = playerSlot switch
        {
            0 => new Vector2(-4.0f, -4.0f),
            1 => new Vector2(4.0f, -4.0f),
            2 => new Vector2(-4.0f, 4.0f),
            _ => new Vector2(4.0f, 4.0f)
        };
        return new Vector3(signX * 72.0f + slotOffset.X, 0.5f, signZ * 72.0f + slotOffset.Y);
    }

    public bool TryGetTeamForPeer(long peerId, out int teamIndex)
    {
        if (_peerTeams.TryGetValue(peerId, out teamIndex))
            return true;

        teamIndex = -1;
        return false;
    }

    public void EliminateTeam(int teamIndex)
    {
        ValidateTeamIndex(teamIndex);
        if (!_teamAlive[teamIndex])
            return;

        _teamAlive[teamIndex] = false;
        _aliveTeams--;
        EmitSignal(SignalName.TeamEliminated, teamIndex);
        EventBus.Instance.EmitPvPvETeamEliminated(teamIndex);
        if (_aliveTeams == 1)
        {
            for (int candidate = 0; candidate < TeamCount; candidate++)
            {
                if (_teamAlive[candidate])
                {
                    EmitSignal(SignalName.MatchWon, candidate);
                    EventBus.Instance.EmitPvPvEMatchWon(candidate);
                    break;
                }
            }
        }
    }

    public void ApplyBossDamage(int teamIndex, float damage)
    {
        ValidateTeamIndex(teamIndex);
        if (!float.IsFinite(damage) || damage <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(damage), "Damage must be finite and positive.");
        if (_bossHealth <= 0.0f)
            return;

        float appliedDamage = Mathf.Min(
            damage * GlobalManager.Instance.GetPermanentDamageMultiplier(),
            _bossHealth);
        _bossHealth -= appliedDamage;
        _teamBossDamage[teamIndex] += appliedDamage;
        if (_bossMaterial is not null)
            _bossMaterial.AlbedoColor = new Color(1.0f, 0.16f, 0.08f).Lerp(Colors.White, _bossHealth / MaximumBossHealth);
        EmitSignal(SignalName.BossHealthChanged, _bossHealth, MaximumBossHealth);
        EventBus.Instance.EmitPvPvEBossHealthChanged(_bossHealth, MaximumBossHealth);

        if (_bossHealth <= 0.0f)
        {
            int winner = GetBossDamageWinner();
            EmitSignal(SignalName.BossDefeated, winner);
            EventBus.Instance.EmitPvPvEBossDefeated(winner);
            if (winner >= 0 && _teamAlive[winner])
            {
                EmitSignal(SignalName.MatchWon, winner);
                EventBus.Instance.EmitPvPvEMatchWon(winner);
            }
        }
    }

    public void ApplyMinibossDamage(int teamIndex, float damage)
    {
        ValidateTeamIndex(teamIndex);
        if (!float.IsFinite(damage) || damage <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(damage), "Damage must be finite and positive.");
        if (!_minibossActive)
            return;

        float appliedDamage = Mathf.Min(
            damage * GlobalManager.Instance.GetPermanentDamageMultiplier(),
            _minibossHealth);
        _minibossHealth -= appliedDamage;
        _teamMinibossDamage[teamIndex] += appliedDamage;
        if (_minibossHealth > 0.0f)
            return;

        _minibossActive = false;
        _minibossDefeatCount++;
        int winner = GetDamageWinner(_teamMinibossDamage);
        string rewardId = $"pvpve_miniboss_{Guid.NewGuid():N}";
        var reward = new PermanentBossRewardPayload
        {
            Mode = "pvpve",
            BossId = "arena_miniboss",
            RewardId = rewardId,
            DefeatCount = _minibossDefeatCount,
            PassiveUpgradeId = "field_training"
        };
        reward.Validate();
        GlobalManager.Instance.RecordPermanentBossRewardJson(GamePayloadJson.Serialize(reward));

        var bossEvent = new ModeBossEventPayload
        {
            Mode = "pvpve",
            BossId = "arena_miniboss",
            TeamIndex = winner,
            Defeated = true,
            RewardId = rewardId
        };
        string bossEventJson = GamePayloadJson.Serialize(bossEvent);
        EmitSignal(SignalName.MinibossEventReceived, bossEventJson);
        EventBus.Instance.EmitPvPvEMinibossEventReceived(bossEventJson);
        BroadcastMinibossEvent("pvpve_boss_defeated", bossEventJson);
        _minibossVisual?.QueueFree();
        _minibossVisual = null;
    }

    public bool DestroyCover(int coverIndex)
    {
        if (coverIndex < 0 || coverIndex >= _coverIntact.Length)
            throw new ArgumentOutOfRangeException(nameof(coverIndex));
        if (!_coverIntact[coverIndex])
            return false;

        _coverIntact[coverIndex] = false;
        EmitSignal(SignalName.CoverDestroyed, coverIndex);
        EventBus.Instance.EmitPvPvECoverDestroyed(coverIndex);
        return true;
    }

    private void BuildArena()
    {
        _aliveTeams = TeamCount;
        MaximumBossHealth = BaseBossHealthPerTeam * TeamCount;
        _bossHealth = MaximumBossHealth;
        Array.Fill(_teamAlive, true);
        Array.Fill(_coverIntact, true);

        var floorCollision = new StaticBody3D { Name = "ArenaFloorCollision" };
        var floorShape = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(ArenaSize, 1.0f, ArenaSize) },
            Position = new Vector3(0.0f, -0.5f, 0.0f)
        };
        floorCollision.AddChild(floorShape);
        AddChild(floorCollision);

        for (int quadrant = 0; quadrant < TeamCount; quadrant++)
        {
            float signX = (quadrant is 0 or 3) ? -1.0f : 1.0f;
            float signZ = (quadrant is 0 or 1) ? -1.0f : 1.0f;
            var biomeFloor = new MeshInstance3D
            {
                Name = $"{BiomeNames[quadrant]}Quadrant",
                Position = new Vector3(signX * 50.0f, 0.01f, signZ * 50.0f),
                Mesh = new PlaneMesh { Size = new Vector2(100.0f, 100.0f) },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = BiomeColors[quadrant],
                    Roughness = 1.0f
                }
            };
            _biomeFloors[quadrant] = biomeFloor;
            AddChild(biomeFloor);
        }

        var boss = new MeshInstance3D
        {
            Name = "ColossalBoss",
            Position = new Vector3(0.0f, 3.0f, 0.0f),
            Mesh = new SphereMesh { Radius = 2.5f, Height = 5.0f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.72f, 0.08f, 0.12f),
                Roughness = 0.35f,
                Metallic = 0.2f
            }
        };
        _bossMaterial = (StandardMaterial3D)boss.MaterialOverride;
        AddChild(boss);
    }

    private void SpawnOfflineDuelParticipants()
    {
        if (!SpawnPracticeBot || P2PNetworkManager.Instance?.IsNetworkActive == true)
            return;
        if (PlayerScene is null || DuelBotScene is null)
            throw new InvalidOperationException(
                "Offline duel requires both the player and duel bot scenes.");

        PlayerController player = PlayerScene.Instantiate<PlayerController>();
        player.Name = "Player";
        player.Position = new Vector3(0.0f, 0.5f, 12.0f);
        AddChild(player);
        _practicePlayer = player;
        player.Died -= OnPracticePlayerDied;
        player.Died += OnPracticePlayerDied;

        DuelBotController bot = DuelBotScene.Instantiate<DuelBotController>();
        bot.Name = "DuelBot";
        bot.Position = new Vector3(0.0f, 0.5f, -12.0f);
        AddChild(bot);

        var layer = new CanvasLayer { Name = "DuelPracticeInterface" };
        AddChild(layer);
        var label = new Label
        {
            Text = "DUEL PRACTICE // Dispara con la mira y usa parry al atacar el bot.",
            Position = new Vector2(24.0f, 20.0f)
        };
        layer.AddChild(label);
    }

    private void OnPracticePlayerDied()
    {
        EliminateTeam(0);
    }

    private void BuildFloorAndBoss()
    {
        AddPoint(Vector3.Zero, Colors.OrangeRed, 4.0f);
        for (int team = 0; team < TeamCount; team++)
        {
            Vector3 basePosition = GetSpawnPosition(team, 0);
            AddPoint(basePosition, BiomeColors[team], 2.0f);
            AddPoint(basePosition + new Vector3(8.0f, 0.0f, 0.0f), Colors.Gold, 1.2f);

            Vector3 minibossPosition = new(
                ((team is 0 or 3) ? -1.0f : 1.0f) * 38.0f,
                0.0f,
                ((team is 0 or 1) ? -1.0f : 1.0f) * 38.0f);
            AddPoint(minibossPosition, Colors.MediumPurple, 1.8f);
            AddLine(basePosition, minibossPosition, Colors.MediumPurple, 0.14f);
            AddLine(basePosition, Vector3.Zero, BiomeColors[team], 0.2f);
        }

        AddPoint(new Vector3(0.0f, 7.0f, 0.0f), Colors.White, 0.8f);
        AddLine(new Vector3(-ArenaSize * 0.5f, 0.05f, -ArenaSize * 0.5f),
            new Vector3(ArenaSize * 0.5f, 0.05f, -ArenaSize * 0.5f), Colors.DimGray, 0.12f);
        AddLine(new Vector3(ArenaSize * 0.5f, 0.05f, -ArenaSize * 0.5f),
            new Vector3(ArenaSize * 0.5f, 0.05f, ArenaSize * 0.5f), Colors.DimGray, 0.12f);
        AddLine(new Vector3(ArenaSize * 0.5f, 0.05f, ArenaSize * 0.5f),
            new Vector3(-ArenaSize * 0.5f, 0.05f, ArenaSize * 0.5f), Colors.DimGray, 0.12f);
        AddLine(new Vector3(-ArenaSize * 0.5f, 0.05f, ArenaSize * 0.5f),
            new Vector3(-ArenaSize * 0.5f, 0.05f, -ArenaSize * 0.5f), Colors.DimGray, 0.12f);

        for (int quadrant = 0; quadrant < TeamCount; quadrant++)
        {
            float signX = (quadrant is 0 or 3) ? -1.0f : 1.0f;
            float signZ = (quadrant is 0 or 1) ? -1.0f : 1.0f;
            Vector3 zipStart = new(signX * 48.0f, 12.0f, signZ * 48.0f);
            Vector3 zipEnd = new(-signX * 48.0f, 12.0f, -signZ * 48.0f);
            AddPoint(zipStart, Colors.Cyan, 0.55f);
            AddPoint(zipEnd, Colors.Cyan, 0.55f);
            AddLine(zipStart, zipEnd, Colors.Cyan, 0.045f);

            Vector3 sniperPosition = new(signX * 88.0f, 8.0f, signZ * 58.0f);
            AddPoint(sniperPosition, Colors.LightSkyBlue, 0.8f);
            AddLine(sniperPosition, Vector3.Zero, new Color(0.3f, 0.55f, 0.8f, 0.45f), 0.035f);

            for (int cover = 0; cover < 4; cover++)
            {
                int coverIndex = quadrant * 4 + cover;
                Vector3 coverPosition = new(
                    signX * (25.0f + (cover % 2) * 5.0f),
                    1.0f,
                    signZ * (10.0f + (cover / 2) * 5.0f));
                AddPoint(coverPosition, Colors.SaddleBrown, 0.75f);
                AddLine(coverPosition + Vector3.Left, coverPosition + Vector3.Right, Colors.SaddleBrown, 0.2f);
            }
        }
    }

    private void BuildPointLineGeometry()
    {
        var points = new PointCloudRenderer { Name = "ArenaPoints", MaximumInstances = 128 };
        points.SetPoints(_points);
        AddChild(points);

        var lines = new LineChainRenderer { Name = "ArenaLines", MaximumInstances = 128 };
        lines.SetGeometry(_points, _lines);
        AddChild(lines);
    }

    private void InitializeTeamAssignments()
    {
        _squadAggregator = new P2PSquadHostAggregator
        {
            Name = "SquadHostAggregator",
            MaximumClients = PlayersPerTeam * TeamCount - 1
        };
        AddChild(_squadAggregator);

        P2PNetworkManager? network = _networkManager;
        if (network is null)
        {
            RegisterPeer(P2PSquadHostAggregator.HostPlayerId);
            return;
        }
        network.PeerJoined -= OnPeerJoined;
        network.PeerJoined += OnPeerJoined;
        network.PeerLeft -= OnPeerLeft;
        network.PeerLeft += OnPeerLeft;
        if (network.IsNetworkActive && network.IsHost)
        {
            RegisterPeer(P2PSquadHostAggregator.HostPlayerId);
            foreach (long peerId in network.Multiplayer.GetPeers())
                RegisterPeer(peerId);
        }
        else if (!network.IsNetworkActive)
        {
            RegisterPeer(P2PSquadHostAggregator.HostPlayerId);
        }
    }

    private void SpawnMiniboss()
    {
        if (_minibossActive)
            return;

        _minibossActive = true;
        _minibossHealth = MinibossMaximumHealth;
        Array.Clear(_teamMinibossDamage);
        _minibossVisual = new Node3D
        {
            Name = $"ArenaMiniboss_{_minibossDefeatCount + 1}",
            Position = new Vector3(0.0f, 3.0f, 18.0f)
        };
        _minibossVisual.AddChild(new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 1.8f, Height = 3.6f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.75f, 0.12f, 0.62f),
                EmissionEnabled = true,
                Emission = new Color(0.32f, 0.03f, 0.25f)
            }
        });
        AddChild(_minibossVisual);

        var bossEvent = new ModeBossEventPayload
        {
            Mode = "pvpve",
            BossId = "arena_miniboss",
            TeamIndex = -1,
            Defeated = false
        };
        string payloadJson = GamePayloadJson.Serialize(bossEvent);
        EmitSignal(SignalName.MinibossEventReceived, payloadJson);
        EventBus.Instance.EmitPvPvEMinibossEventReceived(payloadJson);
        BroadcastMinibossEvent("pvpve_boss_spawned", payloadJson);
    }

    private void OnModeEventReceived(string payloadJson)
    {
        ModeEventPayload modeEvent = GamePayloadJson.Deserialize<ModeEventPayload>(payloadJson);
        modeEvent.Validate();
        if (modeEvent.EventType is not ("pvpve_boss_spawned" or "pvpve_boss_defeated"))
            return;

        ModeBossEventPayload bossEvent =
            GamePayloadJson.Deserialize<ModeBossEventPayload>(modeEvent.PayloadJson);
        bossEvent.Validate();
        if (bossEvent.Mode != "pvpve" || bossEvent.BossId != "arena_miniboss")
            return;

        _minibossActive = !bossEvent.Defeated;
        if (bossEvent.Defeated)
        {
            _minibossVisual?.QueueFree();
            _minibossVisual = null;
            _minibossDefeatCount++;
            var reward = new PermanentBossRewardPayload
            {
                Mode = "pvpve",
                BossId = bossEvent.BossId,
                RewardId = bossEvent.RewardId,
                DefeatCount = _minibossDefeatCount,
                PassiveUpgradeId = "field_training"
            };
            reward.Validate();
            GlobalManager.Instance.RecordPermanentBossRewardJson(GamePayloadJson.Serialize(reward));
        }
        else if (_minibossVisual is null)
        {
            _minibossHealth = MinibossMaximumHealth;
            _minibossVisual = new Node3D
            {
                Name = $"ArenaMiniboss_{_minibossDefeatCount + 1}",
                Position = new Vector3(0.0f, 3.0f, 18.0f)
            };
            _minibossVisual.AddChild(new MeshInstance3D
            {
                Mesh = new SphereMesh { Radius = 1.8f, Height = 3.6f },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.75f, 0.12f, 0.62f),
                    EmissionEnabled = true,
                    Emission = new Color(0.32f, 0.03f, 0.25f)
                }
            });
            AddChild(_minibossVisual);
        }
        string bossEventJson = GamePayloadJson.Serialize(bossEvent);
        EmitSignal(SignalName.MinibossEventReceived, bossEventJson);
        EventBus.Instance.EmitPvPvEMinibossEventReceived(bossEventJson);
    }

    private void BroadcastMinibossEvent(string eventType, string payloadJson)
    {
        P2PNetworkManager? network = _networkManager;
        if (network?.IsHost != true)
            return;

        var modeEvent = new ModeEventPayload
        {
            EventType = eventType,
            PayloadJson = payloadJson
        };
        Error result = network.BroadcastModeEventJson(GamePayloadJson.Serialize(modeEvent));
        if (result != Error.Ok)
            GD.PushError($"PvPvE boss event synchronization failed: {result}.");
    }

    private void OnPeerJoined(long peerId)
    {
        if (_networkManager?.IsHost == true)
            RegisterPeer(peerId);
    }

    private void OnPeerLeft(long peerId)
    {
        if (_peerTeams.Remove(peerId))
            _squadAggregator?.UnregisterPlayerSquad(peerId);
    }

    private async void OnMatchWon(int winningTeamIndex)
    {
        if (_matchRewarded)
            return;

        P2PNetworkManager? network = _networkManager;
        long localPeerId = network?.IsNetworkActive == true
            ? network.Multiplayer.GetUniqueId()
            : P2PSquadHostAggregator.HostPlayerId;
        if (!_peerTeams.TryGetValue(localPeerId, out int localTeam))
        {
            GD.PushError(
                $"[PvPvEArena] No local team is registered for peer {localPeerId}; " +
                "duel reward was not granted.");
            return;
        }

        _matchRewarded = true;
        await LootRewardManager.Instance.OnDuelCompleted(localTeam == winningTeamIndex, 800);
    }

    private void RegisterPeer(long peerId)
    {
        if (_squadAggregator is null || _peerTeams.ContainsKey(peerId))
            return;

        int[] teamLoads = new int[TeamCount];
        foreach (int team in _peerTeams.Values)
            teamLoads[team]++;

        int selectedTeam = 0;
        for (int team = 1; team < TeamCount; team++)
        {
            if (teamLoads[team] < teamLoads[selectedTeam])
                selectedTeam = team;
        }

        if (teamLoads[selectedTeam] >= PlayersPerTeam)
        {
            GD.PushError($"PvPvE arena cannot assign peer {peerId}: all four teams are full.");
            return;
        }

        var squadId = new StringName($"team_{selectedTeam + 1}");
        if (!_squadAggregator.RegisterPlayerSquad(peerId, squadId))
        {
            GD.PushError($"PvPvE arena failed to register peer {peerId} to {squadId}.");
            return;
        }

        int slot = teamLoads[selectedTeam];
        _peerTeams.Add(peerId, selectedTeam);
        EmitSignal(SignalName.TeamAssigned, peerId, selectedTeam, slot);
        EventBus.Instance.EmitPvPvETeamAssigned(peerId, selectedTeam, slot);
    }

    private int GetBossDamageWinner()
    {
        int winner = -1;
        float highestDamage = -1.0f;
        bool tied = false;
        for (int team = 0; team < TeamCount; team++)
        {
            if (_teamBossDamage[team] > highestDamage)
            {
                highestDamage = _teamBossDamage[team];
                winner = team;
                tied = false;
            }
            else if (Mathf.IsEqualApprox(_teamBossDamage[team], highestDamage))
            {
                tied = true;
            }
        }
        return tied ? -1 : winner;
    }

    private int GetDamageWinner(float[] damageByTeam)
    {
        int winner = -1;
        float highestDamage = -1.0f;
        bool tied = false;
        for (int team = 0; team < TeamCount; team++)
        {
            if (!_teamAlive[team])
                continue;
            if (damageByTeam[team] > highestDamage)
            {
                highestDamage = damageByTeam[team];
                winner = team;
                tied = false;
            }
            else if (Mathf.IsEqualApprox(damageByTeam[team], highestDamage))
            {
                tied = true;
            }
        }
        return tied ? -1 : winner;
    }

    private void AddPoint(Vector3 position, Color color, float size) =>
        _points.Add(new PointInstanceData(position, color, size));

    private void AddLine(Vector3 from, Vector3 to, Color color, float thickness)
    {
        int startIndex = _points.Count;
        AddPoint(from, color, 0.05f);
        AddPoint(to, color, 0.05f);
        _lines.Add(new LineInstanceData(startIndex, startIndex + 1, color, thickness));
    }

    private static void ValidateTeamIndex(int teamIndex)
    {
        if (teamIndex < 0 || teamIndex >= TeamCount)
            throw new ArgumentOutOfRangeException(nameof(teamIndex));
    }
}
