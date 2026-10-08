using System;
using System.Collections.Generic;
using Godot;
using ConquerOfDarkness;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace Sinerys.Vision.Modes.Horde;

public partial class HordeModeController : Node3D
{
    public const int MaximumWave = 1000;
    public const int MaximumConcurrentEnemies = 64;
    public const int MaximumSpawnsPerFrame = 4;
    private const int LeaderWaveInterval = 10;
    private const int PermanentBossInterval = 100;
    private const string BossEnemyId = "elite_enforcer";

    private static readonly Vector3[] AttackFronts =
    {
        new(-42.0f, 0.0f, 0.0f),
        new(42.0f, 0.0f, 0.0f),
        new(0.0f, 0.0f, -42.0f),
        new(0.0f, 0.0f, 42.0f)
    };

    private static readonly string[] EnemyRotation =
    {
        "predator_basic",
        "spore_crawler",
        "predator_hunter",
        "rift_stalker",
        "rift_brute"
    };

    private static readonly SquadRole[] SquadRoles =
    {
        SquadRole.Support,
        SquadRole.Cover,
        SquadRole.FlankerLeft,
        SquadRole.FlankerRight
    };

    private readonly List<EnemyController> _activeEnemies = new();
    private readonly List<Node3D> _defenses = new();
    private HordeProgressPayload _progress = new();
    private EnemyFactory? _enemyFactory;
    private Node3D? _enemiesRoot;
    private SquadController? _squadController;
    private PermanentHordeRewardPanel? _permanentRewardPanel;
    private Label? _statusLabel;
    private Button? _nextWaveButton;
    private Button? _squadOrderButton;
    private Button? _squadRoleButton;
    private int _pendingEnemies;
    private int _spawnedInWave;
    private int _waveEnemyCount;
    private int _nextFront;
    private bool _spawningEnabled;
    private bool _waveBossDefeated;
    private bool _pausedForPermanentReward;
    private int _squadOrder;
    private int _squadRole;

    [Signal]
    public delegate void WaveStartedEventHandler(int wave, int enemyCount, int difficulty);

    [Signal]
    public delegate void WaveProgressEventHandler(int wave, int spawned, int total, int active);

    [Signal]
    public delegate void WaveCompletedEventHandler(int wave);

    [Signal]
    public delegate void BossSpawnedEventHandler(int wave, string enemyId);

    [Signal]
    public delegate void MutagenUnlockedEventHandler(string mutagenId, int wave);

    [Signal]
    public delegate void DefenseDeployedEventHandler(string defenseType, Vector3 position);

    [Signal]
    public delegate void ExtractionOpenedEventHandler();

    [Signal]
    public delegate void PermanentBossRewardGrantedEventHandler(string payloadJson);

    public int CurrentWave { get; private set; }
    public int CurrentWaveEnemyCount => _waveEnemyCount;
    public int PendingEnemyCount => _pendingEnemies;
    public int ActiveEnemyCount => _activeEnemies.Count;
    public int SpawnedEnemyCount => _spawnedInWave;
    public int Difficulty => Mathf.Max(1, CurrentWave);
    public int AttackFrontCount => AttackFronts.Length;
    public int DeployedDefenseCount => _defenses.Count;
    public bool IsWaveInProgress => CurrentWave > 0 &&
        (_pendingEnemies > 0 || _activeEnemies.Count > 0);
    public HordeProgressPayload Progress => _progress;

    public override void _Ready()
    {
        _progress = GamePayloadJson.Deserialize<HordeProgressPayload>(GlobalManager.Instance.HordeProgressJson);
        _progress.Validate();
        BuildCampGeometry();
        _enemiesRoot = new Node3D { Name = "Enemies" };
        AddChild(_enemiesRoot);
        BuildHordeHud();
        BuildPlayerSquad();
        _permanentRewardPanel = new PermanentHordeRewardPanel { Name = "PermanentRewardPanel" };
        _permanentRewardPanel.UpgradeApplied += OnHordeUpgradeApplied;
        AddChild(_permanentRewardPanel);
        P2PNetworkManager? network = P2PNetworkManager.Instance;
        if (network is not null)
            network.ModeEventReceived += OnModeEventReceived;
        OpenPendingPermanentReward();
        _enemyFactory = new EnemyFactory();
        _enemyFactory.LoadCatalog();
        ValidateEnemyProfiles();
    }

    public override void _ExitTree()
    {
        _spawningEnabled = false;
        if (_pausedForPermanentReward)
            GetTree().Paused = false;
        P2PNetworkManager? network = P2PNetworkManager.Instance;
        if (network is not null)
            network.ModeEventReceived -= OnModeEventReceived;
        foreach (EnemyController enemy in _activeEnemies)
        {
            if (GodotObject.IsInstanceValid(enemy))
                enemy.Destroyed -= OnEnemyDestroyed;
        }
        _activeEnemies.Clear();
        _enemyFactory?.Dispose();
        _enemyFactory = null;
    }

    public static int GetEnemyCountForWave(int wave)
    {
        if (wave <= 0 || wave > MaximumWave)
            throw new ArgumentOutOfRangeException(nameof(wave));
        return Math.Min(3000, 80 + wave * 8);
    }

    public static int GetDifficultyForWave(int wave)
    {
        if (wave <= 0 || wave > MaximumWave)
            throw new ArgumentOutOfRangeException(nameof(wave));
        return 1 + (wave - 1) / 25;
    }

    public Vector3 GetAttackFront(int frontIndex)
    {
        if (frontIndex < 0 || frontIndex >= AttackFronts.Length)
            throw new ArgumentOutOfRangeException(nameof(frontIndex));
        return AttackFronts[frontIndex];
    }

    public bool StartNextWave()
    {
        if (_enemyFactory is null || _enemiesRoot is null)
            throw new InvalidOperationException("Horde mode has not finished initializing.");
        if (IsWaveInProgress)
            return false;
        if (CurrentWave >= MaximumWave)
        {
            EmitSignal(SignalName.ExtractionOpened);
            return false;
        }

        CurrentWave++;
        _waveEnemyCount = GetEnemyCountForWave(CurrentWave);
        _pendingEnemies = _waveEnemyCount;
        _spawnedInWave = 0;
        _waveBossDefeated = false;
        _spawningEnabled = true;
        _progress.CurrentWave = CurrentWave;
        _progress.HighestWave = Math.Max(_progress.HighestWave, CurrentWave);
        PersistProgress();
        EmitSignal(SignalName.WaveStarted, CurrentWave, _waveEnemyCount, Difficulty);

        if (IsLeaderWave(CurrentWave))
            EmitSignal(SignalName.BossSpawned, CurrentWave, BossEnemyId);
        UnlockMutagensForWave(CurrentWave);
        SpawnWithinBudget();
        return true;
    }

    public bool DeployDefense(string defenseType, Vector3 position)
    {
        if (string.IsNullOrWhiteSpace(defenseType))
            throw new ArgumentException("Defense type cannot be empty.", nameof(defenseType));
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
            throw new ArgumentOutOfRangeException(nameof(position));

        switch (defenseType)
        {
            case "barricade":
                AddBarricade(position);
                break;
            case "mine":
                AddMine(position);
                break;
            case "turret":
                AddTurret(position);
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(defenseType), defenseType, "Supported defenses are barricade, mine, and turret.");
        }

        EmitSignal(SignalName.DefenseDeployed, defenseType, position);
        return true;
    }

    private void BuildCampGeometry()
    {
        var ground = new StaticBody3D { Name = "CampGround" };
        ground.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(120.0f, 1.0f, 120.0f) },
            Position = new Vector3(0.0f, -0.5f, 0.0f)
        });
        AddChild(ground);

        AddBox("FortifiedCamp", new Vector3(0.0f, 1.0f, 0.0f),
            new Vector3(18.0f, 2.0f, 18.0f), new Color(0.26f, 0.32f, 0.34f), true);
        AddBox("ExtractionPoint", new Vector3(0.0f, 0.1f, 10.0f),
            new Vector3(6.0f, 0.2f, 4.0f), Colors.Cyan, false);
        AddPerimeterTurrets();
        BuildAttackFrontGeometry();
        BuildEscapeZiplineGeometry();
        BuildCampPointLineGeometry();
    }

    private void AddPerimeterTurrets()
    {
        for (int index = 0; index < 8; index++)
        {
            float angle = Mathf.Tau * index / 8.0f;
            Vector3 position = new(Mathf.Cos(angle) * 15.0f, 1.5f, Mathf.Sin(angle) * 15.0f);
            AddTurret(position);
        }
    }

    private void BuildAttackFrontGeometry()
    {
        for (int index = 0; index < AttackFronts.Length; index++)
        {
            Vector3 front = AttackFronts[index];
            var marker = new MeshInstance3D
            {
                Name = $"AttackFront{index + 1}",
                Position = front + new Vector3(0.0f, 0.4f, 0.0f),
                Mesh = new SphereMesh { Radius = 0.7f, Height = 1.4f },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.72f, 0.12f, 0.10f),
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
                }
            };
            AddChild(marker);
        }
    }

    private void BuildEscapeZiplineGeometry()
    {
        Vector3 camp = new(0.0f, 1.0f, 0.0f);
        foreach (Vector3 front in AttackFronts)
        {
            Vector3 escape = front * 1.1f + new Vector3(0.0f, 8.0f, 0.0f);
            AddMarker("ZiplineAnchor", escape, Colors.Cyan);
            AddSimpleLine("EscapeZipline", camp, escape, Colors.Cyan, 0.05f);
        }
    }

    private void BuildCampPointLineGeometry()
    {
        var points = new List<PointInstanceData>(16);
        var lines = new List<LineInstanceData>(12);
        points.Add(new PointInstanceData(Vector3.Zero, Colors.Gold, 2.0f));
        for (int index = 0; index < AttackFronts.Length; index++)
        {
            Vector3 front = AttackFronts[index];
            points.Add(new PointInstanceData(front, new Color(0.85f, 0.2f, 0.15f), 1.0f));
            lines.Add(new LineInstanceData(0, index + 1, Colors.OrangeRed, 0.15f));

            Vector3 zipline = front * 1.1f + new Vector3(0.0f, 8.0f, 0.0f);
            points.Add(new PointInstanceData(zipline, Colors.Cyan, 0.45f));
            lines.Add(new LineInstanceData(0, index + 5, Colors.Cyan, 0.04f));
        }

        var pointRenderer = new PointCloudRenderer { Name = "CampPoints", MaximumInstances = 32 };
        pointRenderer.SetPoints(points);
        AddChild(pointRenderer);
        var lineRenderer = new LineChainRenderer { Name = "CampLines", MaximumInstances = 32 };
        lineRenderer.SetGeometry(points, lines);
        AddChild(lineRenderer);
    }

    private void AddBarricade(Vector3 position)
    {
        var body = new StaticBody3D { Name = $"Barricade{_defenses.Count}" };
        body.Position = position;
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(3.0f, 1.5f, 0.5f) }
        });
        AddChild(body);
        AddDefenseMesh(body.Name, position, new Vector3(3.0f, 1.5f, 0.5f), new Color(0.44f, 0.31f, 0.18f));
        _defenses.Add(body);
    }

    private void AddMine(Vector3 position)
    {
        var mine = new Area3D { Name = $"Mine{_defenses.Count}", Position = position };
        mine.AddChild(new CollisionShape3D
        {
            Shape = new SphereShape3D { Radius = 2.0f }
        });
        AddChild(mine);
        AddDefenseMesh(mine.Name, position, new Vector3(0.35f, 0.12f, 0.35f), Colors.OrangeRed);
        _defenses.Add(mine);
    }

    private void AddTurret(Vector3 position)
    {
        var turret = new Node3D { Name = $"Turret{_defenses.Count}", Position = position };
        var mesh = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.45f, BottomRadius = 0.65f, Height = 1.5f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.48f, 0.5f) }
        };
        turret.AddChild(mesh);
        AddChild(turret);
        _defenses.Add(turret);
    }

    private void AddDefenseMesh(string name, Vector3 position, Vector3 size, Color color)
    {
        AddChild(new MeshInstance3D
        {
            Name = $"{name}Visual",
            Position = position + new Vector3(0.0f, size.Y * 0.5f, 0.0f),
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color }
        });
    }

    private void AddBox(string name, Vector3 position, Vector3 size, Color color, bool collision)
    {
        var mesh = new MeshInstance3D
        {
            Name = name,
            Position = position,
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.9f }
        };
        AddChild(mesh);
        if (!collision)
            return;

        var body = new StaticBody3D { Name = $"{name}Collision", Position = position };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
    }

    private void AddMarker(string name, Vector3 position, Color color)
    {
        AddChild(new MeshInstance3D
        {
            Name = $"{name}{_defenses.Count}",
            Position = position,
            Mesh = new SphereMesh { Radius = 0.25f, Height = 0.5f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = color,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }
        });
    }

    private void AddSimpleLine(string name, Vector3 from, Vector3 to, Color color, float thickness)
    {
        var line = new MeshInstance3D { Name = name };
        var points = new[]
        {
            new PointInstanceData(from, color, 0.1f),
            new PointInstanceData(to, color, 0.1f)
        };
        var renderer = new LineChainRenderer { MaximumInstances = 1 };
        renderer.SetGeometry(points, new[] { new LineInstanceData(0, 1, color, thickness) });
        line.AddChild(renderer);
        AddChild(line);
    }

    private void SpawnWithinBudget()
    {
        if (!_spawningEnabled || _enemyFactory is null || _enemiesRoot is null)
            return;

        int spawnBudget = MaximumSpawnsPerFrame;
        while (_pendingEnemies > 0 &&
            _activeEnemies.Count < MaximumConcurrentEnemies &&
            spawnBudget-- > 0)
        {
            string enemyId = GetEnemyIdForSpawn(_spawnedInWave);
            EnemyController? enemy = _enemyFactory.Create(enemyId);
            if (enemy is null)
                throw new InvalidOperationException($"EnemyFactory failed to create '{enemyId}'.");

            int frontIndex = _nextFront;
            _nextFront = (_nextFront + 1) % AttackFronts.Length;
            Vector3 offset = GetSpawnOffset(_spawnedInWave);
            enemy.Position = AttackFronts[frontIndex] + offset;
            enemy.Destroyed += OnEnemyDestroyed;
            _enemiesRoot.AddChild(enemy);
            _activeEnemies.Add(enemy);
            _pendingEnemies--;
            _spawnedInWave++;
        }

        EmitSignal(SignalName.WaveProgress, CurrentWave, _spawnedInWave, _waveEnemyCount, _activeEnemies.Count);
        if (_pendingEnemies == 0 && _activeEnemies.Count == 0)
            CompleteCurrentWave();
    }

    private void OnEnemyDestroyed()
    {
        if (!_spawningEnabled)
            return;

        for (int index = _activeEnemies.Count - 1; index >= 0; index--)
        {
            EnemyController enemy = _activeEnemies[index];
            if (GodotObject.IsInstanceValid(enemy) && enemy.CurrentHealth <= 0.0f)
            {
                bool leaderDefeated = enemy.GetEnemyId() == BossEnemyId;
                enemy.Destroyed -= OnEnemyDestroyed;
                _activeEnemies.RemoveAt(index);
                if (leaderDefeated)
                    RecordLeaderDefeat();
                break;
            }
        }

        CallDeferred(nameof(SpawnWithinBudget));
    }

    private void CompleteCurrentWave()
    {
        if (!_spawningEnabled)
            return;
        _spawningEnabled = false;
        EmitSignal(SignalName.WaveCompleted, CurrentWave);
        if (CurrentWave == MaximumWave)
            EmitSignal(SignalName.ExtractionOpened);
        UpdateHordeHud();
    }

    private void UnlockMutagensForWave(int wave)
    {
        string? mutagen = wave switch
        {
            3 => "strength",
            6 => "speed",
            9 => "perception",
            12 => "regeneration",
            15 => "anomaly",
            _ => null
        };
        if (mutagen is not null)
            EmitSignal(SignalName.MutagenUnlocked, mutagen, wave);
    }

    private string GetEnemyIdForSpawn(int spawnIndex)
    {
        if (IsLeaderWave(CurrentWave) && spawnIndex == 0)
            return BossEnemyId;
        int enemyIndex = (CurrentWave - 1 + spawnIndex) % EnemyRotation.Length;
        return EnemyRotation[enemyIndex];
    }

    private void RecordLeaderDefeat()
    {
        if (_waveBossDefeated)
            return;
        _waveBossDefeated = true;

        if (!_progress.DefeatedLeaderWaves.Contains(CurrentWave))
        {
            _progress.DefeatedLeaderWaves.Add(CurrentWave);
            _progress.DefeatedLeaderWaves.Sort();
        }

        if (CurrentWave % PermanentBossInterval == 0 &&
            !_progress.DefeatedBossMilestones.Contains(CurrentWave))
        {
            _progress.DefeatedBossMilestones.Add(CurrentWave);
            _progress.DefeatedBossMilestones.Sort();
            _progress.SquadSize = Math.Min(16, _progress.SquadSize + 1);
            string rewardId = $"camp_defense_permit_{CurrentWave}";
            _progress.PermanentRewards.Add(rewardId);
            var reward = new PermanentBossRewardPayload
            {
                Mode = "horde",
                BossId = BossEnemyId,
                RewardId = rewardId,
                DefeatCount = _progress.DefeatedBossMilestones.Count,
                HighestWave = CurrentWave
            };
            reward.Validate();
            GlobalManager.Instance.RecordPermanentBossRewardJson(GamePayloadJson.Serialize(reward));
            PersistProgress();
            string rewardJson = GamePayloadJson.Serialize(reward);
            EmitSignal(SignalName.PermanentBossRewardGranted, rewardJson);
            OpenPendingPermanentReward();
            return;
        }

        PersistProgress();
    }

    private void PersistProgress()
    {
        string progressJson = GamePayloadJson.Serialize(_progress);
        GlobalManager.Instance.RecordHordeProgressJson(progressJson);
        P2PNetworkManager? network = P2PNetworkManager.Instance;
        if (network?.IsHost == true)
        {
            var eventPayload = new ModeEventPayload
            {
                EventType = "horde_progress",
                PayloadJson = progressJson
            };
            Error result = network.BroadcastModeEventJson(GamePayloadJson.Serialize(eventPayload));
            if (result != Error.Ok)
                GD.PushError($"Horde progress synchronization failed: {result}.");
        }
    }

    private void OnModeEventReceived(string payloadJson)
    {
        ModeEventPayload modeEvent = GamePayloadJson.Deserialize<ModeEventPayload>(payloadJson);
        modeEvent.Validate();
        if (modeEvent.EventType != "horde_progress")
            return;

        HordeProgressPayload synchronized = GamePayloadJson.Deserialize<HordeProgressPayload>(modeEvent.PayloadJson);
        synchronized.Validate();
        HordeProgressPayload local =
            GamePayloadJson.Deserialize<HordeProgressPayload>(GlobalManager.Instance.HordeProgressJson);
        if (synchronized.HighestWave < local.HighestWave)
            return;

        GlobalManager.Instance.RecordHordeProgressJson(GamePayloadJson.Serialize(synchronized));
        _progress = synchronized;
        foreach (string rewardId in _progress.PermanentRewards)
        {
            const string rewardPrefix = "camp_defense_permit_";
            if (!rewardId.StartsWith(rewardPrefix, StringComparison.Ordinal) ||
                !int.TryParse(rewardId.AsSpan(rewardPrefix.Length), out int rewardWave))
            {
                throw new InvalidOperationException($"Unknown permanent horde reward '{rewardId}'.");
            }

            GlobalManager.Instance.RecordPermanentBossRewardJson(GamePayloadJson.Serialize(
                new PermanentBossRewardPayload
                {
                    Mode = "horde",
                    BossId = BossEnemyId,
                    RewardId = rewardId,
                    DefeatCount = _progress.DefeatedBossMilestones.Count,
                    HighestWave = rewardWave
                }));
        }
        OpenPendingPermanentReward();
        UpdateHordeHud();
    }

    private void OpenPendingPermanentReward()
    {
        PermanentBossRewardPayload? reward = GlobalManager.Instance.GetPendingHordeUpgradeReward();
        if (reward is not null)
        {
            _permanentRewardPanel?.Open(reward);
            if (!GetTree().Paused)
            {
                GetTree().Paused = true;
                _pausedForPermanentReward = true;
            }
        }
    }

    private void OnHordeUpgradeApplied()
    {
        if (_pausedForPermanentReward)
        {
            GetTree().Paused = false;
            _pausedForPermanentReward = false;
        }
        OpenPendingPermanentReward();
        UpdateHordeHud();
    }

    private static bool IsLeaderWave(int wave) =>
        wave > 0 && wave % LeaderWaveInterval == 0;

    private void BuildHordeHud()
    {
        var layer = new CanvasLayer { Name = "HordeHud" };
        AddChild(layer);
        var panel = new PanelContainer
        {
            Position = new Vector2(18.0f, 18.0f),
            CustomMinimumSize = new Vector2(360.0f, 128.0f)
        };
        layer.AddChild(panel);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 6);
        panel.AddChild(layout);

        _statusLabel = new Label();
        layout.AddChild(_statusLabel);
        _nextWaveButton = new Button { Text = "START NEXT WAVE" };
        _nextWaveButton.Pressed += StartWaveFromHud;
        layout.AddChild(_nextWaveButton);

        _squadOrderButton = new Button();
        _squadOrderButton.Pressed += ToggleSquadOrder;
        layout.AddChild(_squadOrderButton);
        _squadRoleButton = new Button();
        _squadRoleButton.Pressed += CycleSquadRole;
        layout.AddChild(_squadRoleButton);
        UpdateHordeHud();
    }

    private void BuildPlayerSquad()
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn")
            ?? throw new InvalidOperationException("Horde mode requires the player scene.");
        if (playerScene.Instantiate() is not Node3D player)
            throw new InvalidOperationException("The player scene root must be a Node3D.");
        player.Name = "HordePlayer";
        player.Position = new Vector3(0.0f, 0.0f, 4.0f);
        AddChild(player);

        _squadController = new SquadController { Name = "HordeSquadController" };
        AddChild(_squadController);
        _squadController.AddMember(player, SquadRole.Support);
        _squadController.SetAggro(0.8f);
    }

    private void StartWaveFromHud()
    {
        StartNextWave();
        UpdateHordeHud();
    }

    private void ToggleSquadOrder()
    {
        _squadOrder = 1 - _squadOrder;
        var command = new HordeSquadCommandPayload
        {
            Role = SquadRoles[_squadRole],
            Retreat = _squadOrder == 1
        };
        ApplySquadCommandJson(GamePayloadJson.Serialize(command));
    }

    private void CycleSquadRole()
    {
        _squadRole = (_squadRole + 1) % SquadRoles.Length;
        var command = new HordeSquadCommandPayload
        {
            Role = SquadRoles[_squadRole],
            Retreat = _squadOrder == 1
        };
        ApplySquadCommandJson(GamePayloadJson.Serialize(command));
    }

    public void ApplySquadCommandJson(string payloadJson)
    {
        HordeSquadCommandPayload command = GamePayloadJson.Deserialize<HordeSquadCommandPayload>(payloadJson);
        command.Validate();
        _squadOrder = command.Retreat ? 1 : 0;
        _squadRole = Array.IndexOf(SquadRoles, command.Role);
        _squadController?.SetAggro(command.Retreat ? 0.1f : 0.8f);
        _squadController?.SetRetreating(command.Retreat);
        foreach (Node3D member in _squadController?.Members ?? Array.Empty<Node3D>())
            member.SetMeta("SquadRole", (int)command.Role);
        UpdateHordeHud();
    }

    private void UpdateHordeHud()
    {
        if (_statusLabel is null)
            return;
        int nextWave = Math.Min(CurrentWave + 1, MaximumWave);
        _statusLabel.Text =
            $"HORDE  {CurrentWave}/{MaximumWave}   ACTIVE {_activeEnemies.Count}   PENDING {_pendingEnemies}\n" +
            $"BEST {_progress.HighestWave}   SQUAD CAPACITY {_progress.SquadSize}/16   BOSS TOKENS {_progress.DefeatedBossMilestones.Count}";
        if (_nextWaveButton is not null)
        {
            _nextWaveButton.Text = CurrentWave >= MaximumWave
                ? "EXTRACTION AVAILABLE"
                : $"START WAVE {nextWave}  ({_waveEnemyCount} HOSTILES)";
            _nextWaveButton.Disabled = IsWaveInProgress || CurrentWave >= MaximumWave;
        }
        if (_squadOrderButton is not null)
            _squadOrderButton.Text = _squadOrder == 0 ? "SQUAD ORDER: ADVANCE" : "SQUAD ORDER: RETREAT";
        if (_squadRoleButton is not null)
            _squadRoleButton.Text = $"SQUAD ROLE: {SquadRoles[_squadRole].ToString().ToUpperInvariant()}";
    }

    private static Vector3 GetSpawnOffset(int spawnIndex)
    {
        int ringIndex = spawnIndex % 16;
        float angle = Mathf.Tau * ringIndex / 16.0f;
        float radius = 2.5f + (spawnIndex / 16 % 3) * 1.5f;
        return new Vector3(Mathf.Cos(angle) * radius, 0.0f, Mathf.Sin(angle) * radius);
    }

    private void ValidateEnemyProfiles()
    {
        foreach (string enemyId in EnemyRotation)
        {
            if (_enemyFactory?.GetData(enemyId) is null)
                throw new InvalidOperationException($"Horde mode requires enemy profile '{enemyId}'.");
        }
    }
}
