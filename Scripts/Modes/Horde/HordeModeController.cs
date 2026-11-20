using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using ConquerOfDarkness;
using ConquerOfDarkness.Core;
using ConquerOfDarkness.Data.DTOs;
using Convergence.Core;
using Convergence.Modes.Horde;
using Convergence.UI;
using Convergence.World;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Core.Pooling;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace Sinerys.Vision.Modes.Horde;

public partial class HordeModeController : Node3D
{
    public const int MaximumWave = 1000;
    public const int DefaultTotalWaves = 20;
    public const int MaximumConcurrentEnemies = 300;
    public const int MaximumSpawnsPerFrame = 4;
    public const int RiskBonusWaves = 5;
    public const float MaximumDynamicSpawnMultiplier = 2.5f;
    public const float MinimumDynamicSpawnMultiplier = 0.5f;
    public const float RiskRewardMultiplier = 2.0f;
    private const float NearbyHordeRadius = 32.0f;
    private const float NearbyHordeRadiusSquared = NearbyHordeRadius * NearbyHordeRadius;
    private const float DefaultSpawnDistance = 42.0f;
    private const float ClaustrophobicSpawnDistance = 18.0f;
    private const int MaximumRetainedEnemiesPerType = 12;
    private const int MaximumWaveEnemyCount = 3000;
    private const float MaximumSpawnMultiplier = 2.5f;
    private const float LodRefreshInterval = 0.25f;
    private const int LeaderWaveInterval = 10;
    private const int PermanentBossInterval = 100;
    private const string BossEnemyId = "elite_enforcer";
    private const string ColossusEnemyId = "elite_colossus";

    private static readonly Vector3[] AttackFronts =
    {
        new(-42.0f, 0.0f, 0.0f),
        new(42.0f, 0.0f, 0.0f),
        new(0.0f, 0.0f, -42.0f),
        new(0.0f, 0.0f, 42.0f)
    };

    private static readonly string[] CombatArchetypes =
    {
        "predator_basic",
        "spore_crawler",
        "predator_hunter",
        "rift_stalker"
    };

    private static readonly string[] PermanentUpgradeIds =
    {
        "vitality",
        "weapon_calibration",
        "field_training"
    };

    private static readonly SquadRole[] SquadRoles =
    {
        SquadRole.Support,
        SquadRole.Cover,
        SquadRole.FlankerLeft,
        SquadRole.FlankerRight
    };

    private readonly List<EnemyController> _activeEnemies = new(MaximumConcurrentEnemies);
    private readonly SemaphoreSlim _materialGate = new(1, 1);
    private readonly GlobalTelemetry _lootTelemetry = new();
    private readonly Dictionary<string, ObjectPool<EnemyController>> _enemyPools =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, EnemyData> _catalogSpawnProfiles =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Node3D> _defenses = new();
    private readonly Dictionary<EnemyController, EnemySpawnTracking> _spawnedCategories = new();
    private HordeProgressPayload _progress = new();
    private EnemyFactory? _enemyFactory;
    private string[] _catalogEnemyIds = Array.Empty<string>();
    private Node3D? _enemiesRoot;
    private SquadController? _squadController;
    private Node3D? _player;
    private PermanentHordeRewardPanel? _permanentRewardPanel;
    private HordeLootAndScoringSystem? _lootAndScoring;
    private HordeScoreboardController? _scoreboard;
    private PanelContainer? _extractionPanel;
    private Label? _extractionLabel;
    private Button? _riskButton;
    private HordeMutatorManager? _mutatorManager;
    private Label? _statusLabel;
    private SwarmDensityManager? _swarmDensity;
    private BreachDirectorAI? _breachDirector;
    private BreachDirective _currentDirective = new(1.0f, 40, false, 0.0f);
    private Button? _nextWaveButton;
    private Button? _squadOrderButton;
    private Button? _squadRoleButton;
    private int _pendingEnemies;
    private int _spawnedInWave;
    private int _waveEnemyCount;
    private int _nextFront;
    private bool _spawningEnabled;
    private bool _completionSavePending;
    private bool _deathExitPending;
    private bool _deathFinalizationStarted;
    private bool _awaitingExtractionChoice;
    private bool _riskRunActive;
    private bool _runEnded;
    private bool _waveBossDefeated;
    private bool _pausedForPermanentReward;
    private int _squadOrder;
    private int _squadRole;
    private string _lastKill = "--";
    private int _pendingScrapMaterial;
    private int _enemyDefeatsInFlight;
    private int _riskFinalWave;
    private bool _firstBloodHandled;
    private float _lodRefreshTimer;
    private float _directorRefreshTimer;
    private float _claustrophobiaLevel;
    private float _dynamicSpawnMultiplier = 1.0f;
    private int _dynamicMaximumConcurrentEnemies = MaximumConcurrentEnemies;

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

    [Export(PropertyHint.Range, "20,1000,1")]
    public int TotalWaves { get; set; } = DefaultTotalWaves;

    public int CurrentWave { get; private set; }
    public int CurrentWaveEnemyCount => _waveEnemyCount;
    public float DynamicSpawnMultiplier => _dynamicSpawnMultiplier;
    public int DynamicMaximumConcurrentEnemies => _dynamicMaximumConcurrentEnemies;
    public int PendingEnemyCount => _pendingEnemies;
    public int ActiveEnemyCount => _activeEnemies.Count;
    public int ActiveHordeCount => _swarmDensity?.ActiveHordeCount ?? 0;
    public int ActiveNearbyHordeCount => _swarmDensity?.ActiveNearbyHordeCount ?? 0;
    public int ActiveElitesCount => _swarmDensity?.ActiveElitesCount ?? 0;
    public int ActiveBossCount => _swarmDensity?.ActiveBossCount ?? 0;
    public string[] ActiveEnemyIds
    {
        get
        {
            var enemyIds = new string[_activeEnemies.Count];
            for (int index = 0; index < _activeEnemies.Count; index++)
                enemyIds[index] = _activeEnemies[index].GetEnemyId();
            return enemyIds;
        }
    }

    public BreachDirective CurrentBreachDirective => _currentDirective;
    public int PooledEnemyCount
    {
        get
        {
            int count = 0;
            foreach (ObjectPool<EnemyController> pool in _enemyPools.Values)
                count += pool.AvailableCount;
            return count;
        }
    }
    public int SpawnedEnemyCount => _spawnedInWave;
    public int Difficulty => Mathf.Max(1, CurrentWave);
    public int AttackFrontCount => AttackFronts.Length;
    public int DeployedDefenseCount => _defenses.Count;
    public bool IsWaveInProgress => CurrentWave > 0 &&
        (_pendingEnemies > 0 || _activeEnemies.Count > 0);
    public HordeProgressPayload Progress => _progress;

    public void SetClaustrophobiaLevel(float level)
    {
        if (!float.IsFinite(level) || level is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(level));
        _claustrophobiaLevel = level;
    }

    public override void _Ready()
    {
        if (TotalWaves is < DefaultTotalWaves or > MaximumWave)
            throw new InvalidOperationException(
                $"{nameof(TotalWaves)} must be between {DefaultTotalWaves} and {MaximumWave}.");

        _progress = GamePayloadJson.Deserialize<HordeProgressPayload>(GlobalManager.Instance.HordeProgressJson);
        _progress.Validate();
        _lootAndScoring = new HordeLootAndScoringSystem { Name = "HordeLootAndScoringSystem" };
        AddChild(_lootAndScoring);
        _lootAndScoring.InitializeSynapse();
        _lootAndScoring.ScoreChanged += OnScoreChanged;
        WaveStarted += OnWaveStarted;
        _mutatorManager = new HordeMutatorManager { Name = "HordeMutatorManager" };
        AddChild(_mutatorManager);
        _mutatorManager.RollMutator();
        BuildCampGeometry();
        var specializedDataLoader = new SpecializedDataMasterLoader();
        BreachDirectorRulesDto breachRules = specializedDataLoader.LoadBreachDirectorRules();
        _swarmDensity = new SwarmDensityManager { Name = "SwarmDensityManager" };
        _swarmDensity.Configure(breachRules);
        AddChild(_swarmDensity);
        _breachDirector = new BreachDirectorAI { Name = "BreachDirectorAI" };
        _breachDirector.Configure(breachRules);
        _breachDirector.DistortionTriggered += OnBreachDistortionTriggered;
        AddChild(_breachDirector);
        _enemiesRoot = new Node3D { Name = "Enemies" };
        AddChild(_enemiesRoot);
        BuildHordeHud();
        BuildPlayerSquad();
        _permanentRewardPanel = new PermanentHordeRewardPanel { Name = "PermanentRewardPanel" };
        _permanentRewardPanel.UpgradeApplied += OnHordeUpgradeApplied;
        _permanentRewardPanel.RewardOpened += PauseForPermanentReward;
        AddChild(_permanentRewardPanel);
        P2PNetworkManager? network = P2PNetworkManager.Instance;
        if (network is not null)
            network.ModeEventReceived += OnModeEventReceived;
        _enemyFactory = new EnemyFactory();
        _enemyFactory.LoadCatalog();
        ValidateEnemyProfiles();
        PrewarmEnemyPools();
    }

    public override void _ExitTree()
    {
        _spawningEnabled = false;
        WaveStarted -= OnWaveStarted;
        _mutatorManager?.QueueFree();
        if (_lootAndScoring is not null)
            _lootAndScoring.ScoreChanged -= OnScoreChanged;
        _lootAndScoring?.ShutdownSynapse();
        if (_pausedForPermanentReward)
            GetTree().Paused = false;
        if (_player is PlayerController player && GodotObject.IsInstanceValid(player))
        {
            player.Died -= OnPlayerDied;
            player.ParrySucceeded -= OnPlayerParrySucceeded;
        }
        P2PNetworkManager? network = P2PNetworkManager.Instance;
        if (network is not null)
            network.ModeEventReceived -= OnModeEventReceived;
        if (_breachDirector is not null)
            _breachDirector.DistortionTriggered -= OnBreachDistortionTriggered;
        foreach (EnemyController enemy in _activeEnemies)
        {
            if (GodotObject.IsInstanceValid(enemy))
            {
                enemy.Destroyed -= OnEnemyDestroyed;
                enemy.PoolReturnHandler = null;
            }
        }
        foreach (ObjectPool<EnemyController> pool in _enemyPools.Values)
        {
            pool.ReleaseAll();
            pool.ClearAvailable();
        }
        _enemyPools.Clear();
        _activeEnemies.Clear();
        _enemyFactory?.Dispose();
        _enemyFactory = null;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_lootAndScoring is { IsActive: true } lootAndScoring)
            lootAndScoring.SynapseProcess(delta, _lootTelemetry);

        UpdateSynapseTelemetry();
        _directorRefreshTimer += (float)delta;
        if (_directorRefreshTimer >= LodRefreshInterval)
        {
            _directorRefreshTimer -= LodRefreshInterval;
            RefreshBreachDirective();
        }

        if (_spawningEnabled &&
            _pendingEnemies > 0 &&
            _activeEnemies.Count < _dynamicMaximumConcurrentEnemies)
        {
            SpawnWithinBudget();
        }

        _lodRefreshTimer += (float)delta;
        if (_lodRefreshTimer < LodRefreshInterval)
            return;

        _lodRefreshTimer -= LodRefreshInterval;
        if (_player is null || !GodotObject.IsInstanceValid(_player))
            _player = GetTree().GetFirstNodeInGroup("Player") as Node3D;
        if (_player is null)
            return;

        Vector3 playerPosition = _player.GlobalPosition;
        for (int index = 0; index < _activeEnemies.Count; index++)
        {
            EnemyController enemy = _activeEnemies[index];
            if (!GodotObject.IsInstanceValid(enemy))
                continue;

            float distanceSquared = enemy.GlobalPosition.DistanceSquaredTo(playerPosition);
            if (_spawnedCategories.TryGetValue(enemy, out EnemySpawnTracking tracking) &&
                tracking.Category == EnemyCategory.Horde)
            {
                bool isNearby = distanceSquared <= NearbyHordeRadiusSquared;
                if (isNearby != tracking.IsNearby)
                {
                    _swarmDensity?.UpdateHordeProximity(tracking.IsNearby, isNearby);
                    _spawnedCategories[enemy] = tracking with { IsNearby = isNearby };
                }
            }

            int tickInterval = distanceSquared <= 625.0f ? 1
                : distanceSquared <= 2500.0f ? 2
                : distanceSquared <= 7225.0f ? 4
                : 8;
            enemy.SetSimulationTickInterval(tickInterval);
        }
    }

    public void SetDynamicSpawnMultiplier(float multiplier)
    {
        if (!float.IsFinite(multiplier))
            throw new ArgumentOutOfRangeException(nameof(multiplier));

        _dynamicSpawnMultiplier = Mathf.Clamp(
            multiplier,
            MinimumDynamicSpawnMultiplier,
            MaximumDynamicSpawnMultiplier);
        UpdateWaveSpawnTarget();
    }

    public void SetDynamicMaximumConcurrentEnemies(int maximumEnemies)
    {
        if (maximumEnemies < 1 || maximumEnemies > MaximumConcurrentEnemies)
            throw new ArgumentOutOfRangeException(nameof(maximumEnemies));

        _dynamicMaximumConcurrentEnemies = maximumEnemies;
    }

    public static int GetEnemyCountForWave(int wave)
    {
        if (wave <= 0 || wave > MaximumWave)
            throw new ArgumentOutOfRangeException(nameof(wave));
        return wave switch
        {
            <= 5 => 50,
            <= 10 => 60,
            <= 15 => 80,
            < DefaultTotalWaves => 100,
            DefaultTotalWaves => 30,
            _ => Math.Min(120, 100 + (wave - DefaultTotalWaves) * 4)
        };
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
        if (_runEnded || IsWaveInProgress || _completionSavePending)
            return false;
        int lastWave = _riskRunActive ? _riskFinalWave : TotalWaves;
        if (CurrentWave >= lastWave)
        {
            OpenExtractionDecision();
            return false;
        }

        CurrentWave++;
        RefreshBreachDirective();
        _waveEnemyCount = CalculateWaveEnemyCount();
        _pendingEnemies = _waveEnemyCount;
        _spawnedInWave = 0;
        _waveBossDefeated = false;
        _spawningEnabled = true;
        _progress.CurrentWave = CurrentWave;
        _progress.HighestWave = Math.Max(_progress.HighestWave, CurrentWave);
        PersistProgress();
        EmitSignal(SignalName.WaveStarted, CurrentWave, _waveEnemyCount, Difficulty);
        EventBus.Instance.EmitHordeWaveStarted(CurrentWave, _waveEnemyCount, Difficulty);

        if (IsLeaderWave(CurrentWave) || CurrentWave == TotalWaves)
        {
            string bossId = CurrentWave == DefaultTotalWaves ? ColossusEnemyId : BossEnemyId;
            EmitSignal(SignalName.BossSpawned, CurrentWave, bossId);
            EventBus.Instance.EmitHordeBossSpawned(CurrentWave, bossId);
        }
        UnlockMutagensForWave(CurrentWave);
        SpawnWithinBudget();
        return true;
    }

    private void OpenExtractionDecision()
    {
        if (_awaitingExtractionChoice || _runEnded)
            return;

        _awaitingExtractionChoice = true;
        EmitSignal(SignalName.ExtractionOpened);
        UpdateHordeHud();
    }

    private void OnExtractFromHorde()
    {
        if (!_awaitingExtractionChoice || _completionSavePending)
            return;

        if (_riskRunActive && CurrentWave >= _riskFinalWave)
        {
            RetryRiskRunRewardAndExtract();
            return;
        }

        if (!_riskRunActive &&
            CurrentWave >= TotalWaves &&
            ((_lootAndScoring?.UnbankedPoints ?? 0) > 0 || _pendingScrapMaterial > 0))
        {
            RetryBaseRewardAndExtract();
            return;
        }

        _awaitingExtractionChoice = false;
        _runEnded = true;
        AIOrchestrator.Instance?.StateMachine?.StartExtraction();
        UpdateHordeHud();
        SceneTransitionManager.Instance.TransitionToSSAlluvion();
    }

    private async void RetryBaseRewardAndExtract()
    {
        if (_completionSavePending)
            return;

        _completionSavePending = true;
        if (_pendingScrapMaterial > 0 &&
            !await FlushPendingScrapAsync(flushPartialStack: true))
        {
            _completionSavePending = false;
            GD.PushError("[HordeMode] Pending scrap could not be saved; extraction remains available to retry.");
            UpdateHordeHud();
            return;
        }

        int pointsToBank = _lootAndScoring?.UnbankedPoints ?? 0;
        if (pointsToBank > 0)
        {
            bool rewardGranted = await LootRewardManager.Instance.OnHordeWaveCompleted(
                CurrentWave,
                pointsToBank);
            if (!rewardGranted)
            {
                _completionSavePending = false;
                GD.PushError("[HordeMode] Base Horde loot could not be saved; extraction remains available to retry.");
                UpdateHordeHud();
                return;
            }

            (_lootAndScoring
                ?? throw new InvalidOperationException("Horde scoring system is not initialized."))
                .MarkPointsBanked(pointsToBank);
        }

        _completionSavePending = false;
        _awaitingExtractionChoice = false;
        _runEnded = true;
        AIOrchestrator.Instance?.StateMachine?.StartExtraction();
        UpdateHordeHud();
        SceneTransitionManager.Instance.TransitionToSSAlluvion();
    }

    private void OnContinueRiskRun()
    {
        if (!_awaitingExtractionChoice || _completionSavePending || _riskRunActive)
            return;
        if (TotalWaves > MaximumWave - RiskBonusWaves)
        {
            GD.PushError("[HordeMode] Five risk waves exceed the supported maximum wave.");
            return;
        }

        _awaitingExtractionChoice = false;
        _riskRunActive = true;
        _riskFinalWave = TotalWaves + RiskBonusWaves;
        UpdateHordeHud();
        StartNextWave();
    }

    private async Task<bool> TryBankRiskRunRewardAsync()
    {
        if (_pendingScrapMaterial > 0 &&
            !await FlushPendingScrapAsync(flushPartialStack: true))
        {
            return false;
        }

        int pointsToBank = _lootAndScoring?.UnbankedPoints ?? 0;
        int doubledPoints = (int)Math.Min(
            int.MaxValue,
            Math.Round(pointsToBank * (double)RiskRewardMultiplier));
        bool rewardGranted = await LootRewardManager.Instance.OnHordeWaveCompleted(
            CurrentWave,
            doubledPoints);
        if (!rewardGranted)
        {
            return false;
        }

        if (pointsToBank > 0)
        {
            (_lootAndScoring
                ?? throw new InvalidOperationException("Horde scoring system is not initialized."))
                .MarkPointsBanked(pointsToBank);
        }

        return true;
    }

    private async void RetryRiskRunRewardAndExtract()
    {
        if (_completionSavePending)
            return;

        _completionSavePending = true;
        if (!await TryBankRiskRunRewardAsync())
        {
            _completionSavePending = false;
            GD.PushError("[HordeMode] Risk reward could not be saved; extraction remains available to retry.");
            UpdateHordeHud();
            return;
        }

        _completionSavePending = false;
        _awaitingExtractionChoice = false;
        _riskRunActive = false;
        _runEnded = true;
        AIOrchestrator.Instance?.StateMachine?.StartExtraction();
        UpdateHordeHud();
        SceneTransitionManager.Instance.TransitionToSSAlluvion();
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
            case "euclidean_anchor":
                AddEuclideanAnchor(position);
                break;
            case "emp_turret":
                AddEmpTurret(position);
                break;
            case "distortion_beacon":
                AddSignalBeacon("DistortionBeacon", position, new Color(0.67f, 0.22f, 0.88f), "DistortionBeacons");
                break;
            case "spectrum_telemetry":
                AddSignalBeacon("SpectrumTelemetry", position, new Color(0.15f, 0.82f, 0.9f), "SpectrumTelemetryModules");
                break;
            case "directional_field":
                AddSignalBeacon("DirectionalFieldEmitter", position, new Color(0.38f, 0.9f, 0.43f), "DirectionalFieldEmitters");
                break;
            case "sensor_drone":
                AddSignalBeacon("ScoutSensorDrone", position, new Color(0.24f, 0.88f, 0.92f), "ScoutSensorDrones");
                break;
            case "stf_resupply_cache":
                AddSignalBeacon("StfResupplyCache", position, new Color(0.92f, 0.72f, 0.22f), "StfResupplyCaches");
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(defenseType),
                    defenseType,
                    "Unsupported defense deployment type.");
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

    private void AddEuclideanAnchor(Vector3 position)
    {
        var anchor = new Node3D { Name = $"EuclideanAnchor{_defenses.Count}", Position = position };
        anchor.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.18f, BottomRadius = 0.55f, Height = 1.8f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.12f, 0.85f, 1.0f),
                EmissionEnabled = true,
                Emission = new Color(0.05f, 0.45f, 0.65f)
            }
        });
        anchor.AddToGroup("EuclideanAnchors");
        AddChild(anchor);
        _defenses.Add(anchor);
    }

    private void AddEmpTurret(Vector3 position)
    {
        AddTurret(position);
        Node3D turret = _defenses[^1];
        turret.Name = $"EmpTurret{_defenses.Count - 1}";
        turret.SetMeta("EmpEnabled", true);
        if (turret.GetChild(0) is MeshInstance3D mesh &&
            mesh.MaterialOverride is StandardMaterial3D material)
        {
            material.AlbedoColor = new Color(0.15f, 0.82f, 1.0f);
            material.EmissionEnabled = true;
            material.Emission = new Color(0.04f, 0.35f, 0.65f);
        }
    }

    private void AddSignalBeacon(string name, Vector3 position, Color color, string group)
    {
        var beacon = new Node3D { Name = $"{name}{_defenses.Count}", Position = position };
        beacon.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.12f, BottomRadius = 0.5f, Height = 1.6f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = color,
                EmissionEnabled = true,
                Emission = color * 0.45f
            }
        });
        beacon.AddToGroup(group);
        AddChild(beacon);
        _defenses.Add(beacon);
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
        int spawnedThisCall = 0;
        while (_pendingEnemies > 0 &&
            _activeEnemies.Count < _dynamicMaximumConcurrentEnemies &&
            spawnBudget-- > 0)
        {
            string enemyId = GetEnemyIdForSpawn(_spawnedInWave);
            EnemyCategory category = GetEnemyCategory(enemyId);
            Vector3 offset = GetSpawnOffset(_spawnedInWave);
            int frontIndex = _nextFront;
            Vector3 spawnPosition = AttackFronts[frontIndex] + offset;
            if (_player is not null && _claustrophobiaLevel > 0.7f)
            {
                float pressure = Mathf.InverseLerp(0.7f, 1.0f, _claustrophobiaLevel);
                float spawnDistance = Mathf.Lerp(
                    DefaultSpawnDistance,
                    ClaustrophobicSpawnDistance,
                    pressure);
                Vector3 playerPosition = _enemiesRoot.ToLocal(_player.GlobalPosition);
                spawnPosition = playerPosition +
                    AttackFronts[frontIndex].Normalized() * spawnDistance +
                    offset;
            }
            bool isNearby = category == EnemyCategory.Horde &&
                (_player is null ||
                 _enemiesRoot.ToGlobal(spawnPosition)
                     .DistanceSquaredTo(_player.GlobalPosition) <= NearbyHordeRadiusSquared);
            if (_swarmDensity is null || !_swarmDensity.CanSpawnEnemy(category, isNearby))
                break;

            EnemyController enemy = AcquireEnemy(enemyId);

            _nextFront = (_nextFront + 1) % AttackFronts.Length;
            enemy.Position = spawnPosition;
            enemy.Destroyed += OnEnemyDestroyed;
            _swarmDensity.RegisterSpawn(category, isNearby);
            _spawnedCategories.Add(enemy, new EnemySpawnTracking(
                category,
                category == EnemyCategory.Horde && isNearby));
            if (category == EnemyCategory.Boss)
            {
                enemy.AddToGroup(BreachAnomalyEffects.MythicBossGroup);
                enemy.SetMeta("SonicDistortionActive", _currentDirective.EnableSonicDistortion);
                enemy.SetMeta("PhantomDuplicateUiJitter", _currentDirective.PhantomUiJitter);
            }
            _enemiesRoot.AddChild(enemy);
            _activeEnemies.Add(enemy);
            _pendingEnemies--;
            _spawnedInWave++;
            spawnedThisCall++;
        }

        if (spawnedThisCall == 0 && _pendingEnemies > 0)
            return;

        EmitSignal(SignalName.WaveProgress, CurrentWave, _spawnedInWave, _waveEnemyCount, _activeEnemies.Count);
        EventBus.Instance.EmitHordeWaveProgress(
            CurrentWave,
            _spawnedInWave,
            _waveEnemyCount,
            _activeEnemies.Count);
        if (_pendingEnemies == 0 && _activeEnemies.Count == 0 && _enemyDefeatsInFlight == 0)
            CompleteCurrentWave();
    }

    private async void OnEnemyDestroyed()
    {
        if (!_spawningEnabled)
            return;

        _enemyDefeatsInFlight++;
        try
        {
            for (int index = _activeEnemies.Count - 1; index >= 0; index--)
            {
                EnemyController enemy = _activeEnemies[index];
                if (!GodotObject.IsInstanceValid(enemy) || enemy.CurrentHealth > 0.0f)
                    continue;

                bool leaderDefeated = enemy.GetEnemyId() == BossEnemyId ||
                    (enemy.GetEnemyId() == ColossusEnemyId && CurrentWave == DefaultTotalWaves);
                _lastKill = enemy.GetEnemyId();
                Vector3 deathPosition = enemy.GlobalPosition;
                enemy.Destroyed -= OnEnemyDestroyed;
                _activeEnemies.RemoveAt(index);
                if (_spawnedCategories.Remove(enemy, out EnemySpawnTracking tracking))
                    _swarmDensity?.UnregisterSpawn(tracking.Category, tracking.IsNearby);
                enemy.RemoveFromGroup(BreachAnomalyEffects.MythicBossGroup);
                (_lootAndScoring
                    ?? throw new InvalidOperationException("Horde scoring system is not initialized."))
                    .OnEnemyKilled(100, deathPosition);
                _pendingScrapMaterial++;
                await BountyManager.Instance.RecordKillAsync();
                if (_pendingScrapMaterial >= 10 &&
                    !(_riskRunActive && CurrentWave > TotalWaves))
                {
                    if (!await FlushPendingScrapAsync(flushPartialStack: false))
                        GD.PushError("[HordeMode] Scrap material reward could not be saved.");
                }

                _mutatorManager?.ApplyEnemyDeath(deathPosition, _player as PlayerController);
                if (!_firstBloodHandled)
                {
                    _firstBloodHandled = true;
                    await AchievementManager.Instance.UnlockAchievementAsync(
                        "first_blood",
                        "FIRST BLOOD",
                        "Eliminated your first hostile.");
                }

                if (leaderDefeated)
                {
                    RecordLeaderDefeat();
                    bool platingGranted =
                        await LootRewardManager.Instance.AddMaterialAsync("plating", 2);
                    bool coreGranted =
                        await LootRewardManager.Instance.AddMaterialAsync("core", 1);
                    if (!platingGranted || !coreGranted)
                        GD.PushError("[HordeMode] Boss engineering materials could not be saved.");

                    if (CurrentWave == TotalWaves)
                    {
                        await AchievementManager.Instance.UnlockAchievementAsync(
                            "colossus_slayer",
                            "COLOSSUS FALLEN",
                            "Survived the final Horde wave and defeated its Colossus.");
                    }
                }

                break;
            }
        }
        finally
        {
            _enemyDefeatsInFlight--;
            if (_spawningEnabled && _pendingEnemies == 0 && _activeEnemies.Count == 0)
                CallDeferred(nameof(SpawnWithinBudget));
        }
    }

    private async Task<bool> FlushPendingScrapAsync(
        bool flushPartialStack,
        bool retainHalf = false)
    {
        await _materialGate.WaitAsync();
        try
        {
            int pendingAmount = _pendingScrapMaterial;
            int amount = retainHalf
                ? pendingAmount / 2 + pendingAmount % 2
                : flushPartialStack
                    ? pendingAmount
                    : pendingAmount / 10 * 10;
            if (amount == 0)
            {
                if (retainHalf)
                    _pendingScrapMaterial = 0;
                return true;
            }

            if (!await LootRewardManager.Instance.AddMaterialAsync("scrap", amount))
                return false;

            _pendingScrapMaterial = retainHalf ? 0 : pendingAmount - amount;
            if (retainHalf && pendingAmount > amount)
                GD.Print($"[HordeMode] Risk run failed; {pendingAmount - amount} unbanked scrap was lost.");
            return true;
        }
        finally
        {
            _materialGate.Release();
        }
    }

    private async void CompleteCurrentWave()
    {
        if (!_spawningEnabled || _completionSavePending)
            return;

        _spawningEnabled = false;
        _completionSavePending = true;
        bool riskBonusWave = _riskRunActive && CurrentWave > TotalWaves;
        bool finalRiskWave = riskBonusWave && CurrentWave >= _riskFinalWave;
        bool scrapSaved = true;
        if (!riskBonusWave || finalRiskWave)
        {
            scrapSaved = await FlushPendingScrapAsync(flushPartialStack: true);
            if (!scrapSaved)
                GD.PushError("[HordeMode] Remaining scrap material could not be saved.");
        }
        int pointsToBank = _lootAndScoring?.UnbankedPoints ?? 0;
        LootRewardManager lootRewardManager = LootRewardManager.Instance;
        bool rewardGranted = true;
        if (!riskBonusWave)
        {
            rewardGranted = await lootRewardManager.OnHordeWaveCompleted(CurrentWave, pointsToBank);
            if (!rewardGranted && _runEnded)
                rewardGranted = await lootRewardManager.DepositPointsAsync(pointsToBank);
        }
        else if (finalRiskWave)
        {
            rewardGranted = scrapSaved && await TryBankRiskRunRewardAsync();
        }

        if (rewardGranted && pointsToBank > 0 && !riskBonusWave)
        {
            (_lootAndScoring
                ?? throw new InvalidOperationException("Horde scoring system is not initialized."))
                .MarkPointsBanked(pointsToBank);
        }
        else if (!rewardGranted)
        {
            GD.PushError(
                $"[HordeMode] Wave {CurrentWave} reward was not saved; {pointsToBank} earned points remain unbanked.");
        }

        _completionSavePending = false;
        if (_deathExitPending)
        {
            await FinalizePlayerDeathAsync();
            return;
        }
        EmitSignal(SignalName.WaveCompleted, CurrentWave);
        EventBus.Instance.EmitHordeWaveCompleted(CurrentWave);
        if (CurrentWave == TotalWaves && !_runEnded)
        {
            OpenExtractionDecision();
        }
        else if (riskBonusWave && finalRiskWave)
        {
            if (rewardGranted)
            {
                _riskRunActive = false;
                _runEnded = true;
                AIOrchestrator.Instance?.StateMachine?.StartExtraction();
                SceneTransitionManager.Instance.TransitionToSSAlluvion();
            }
            else
            {
                GD.PushError("[HordeMode] Final risk reward was not saved; choose extraction to retry.");
                OpenExtractionDecision();
            }
        }
        else if (riskBonusWave && CurrentWave < _riskFinalWave)
        {
            StartNextWave();
        }
        UpdateHordeHud();
    }

    private async void OnPlayerDied()
    {
        if (_runEnded)
            return;

        _runEnded = true;
        _spawningEnabled = false;
        _pendingEnemies = 0;
        if (_completionSavePending)
        {
            _deathExitPending = true;
            UpdateHordeHud();
            return;
        }

        await FinalizePlayerDeathAsync();
    }

    private async Task FinalizePlayerDeathAsync()
    {
        if (_deathFinalizationStarted)
            return;

        _deathFinalizationStarted = true;
        _deathExitPending = false;
        _completionSavePending = true;
        bool lostHalfOfRiskLoot = _riskRunActive && CurrentWave > TotalWaves;
        if (!await FlushPendingScrapAsync(
                flushPartialStack: true,
                retainHalf: lostHalfOfRiskLoot))
        {
            GD.PushError("[HordeMode] Remaining scrap material could not be saved after defeat.");
        }
        int pointsToBank = _lootAndScoring?.UnbankedPoints ?? 0;
        int pointsToDeposit = lostHalfOfRiskLoot
            ? pointsToBank / 2 + pointsToBank % 2
            : pointsToBank;
        if (lostHalfOfRiskLoot)
            GD.Print($"[HordeMode] Risk run failed; half of {pointsToBank} unbanked points were lost.");
        bool rewardGranted = await LootRewardManager.Instance.DepositPointsAsync(pointsToDeposit);
        if (rewardGranted && pointsToBank > 0)
        {
            (_lootAndScoring
                ?? throw new InvalidOperationException("Horde scoring system is not initialized."))
                .MarkPointsBanked(pointsToBank);
        }
        else if (!rewardGranted)
        {
            GD.PushError(
                $"[HordeMode] Player died; {pointsToBank} earned points could not be saved.");
        }

        _completionSavePending = false;
        UpdateHordeHud();

        GlobalManager.Instance.SetState(GameState.MainMenu);
        SceneTransitionManager.Instance.TransitionToMainMenu();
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
        if (CurrentWave == DefaultTotalWaves &&
            spawnIndex >= GetConfiguredBaseEnemyCount(CurrentWave))
            return ColossusEnemyId;
        if (CurrentWave != DefaultTotalWaves && IsLeaderWave(CurrentWave) && spawnIndex == 0)
            return BossEnemyId;
        int baseCount = GetConfiguredBaseEnemyCount(CurrentWave);
        int eliteCount = GetConfiguredEliteCount(CurrentWave);
        if (spawnIndex >= baseCount && spawnIndex < baseCount + eliteCount)
            return ColossusEnemyId;
        if (spawnIndex >= baseCount + eliteCount)
            spawnIndex -= baseCount + eliteCount;
        if (_catalogEnemyIds.Length == 0)
            throw new InvalidOperationException("The Horde enemy template catalog is empty.");

        int enemyIndex = (CurrentWave - 1 + spawnIndex) % _catalogEnemyIds.Length;
        return _catalogEnemyIds[enemyIndex];
    }

    private EnemyCategory GetEnemyCategory(string enemyId)
    {
        if (string.Equals(enemyId, ColossusEnemyId, StringComparison.OrdinalIgnoreCase))
            return CurrentWave == DefaultTotalWaves && TotalWaves == DefaultTotalWaves
                ? EnemyCategory.Boss
                : EnemyCategory.Elite;
        if (string.Equals(enemyId, BossEnemyId, StringComparison.OrdinalIgnoreCase))
            return EnemyCategory.Boss;

        string role = _catalogSpawnProfiles.TryGetValue(enemyId, out EnemyData? catalogData)
            ? catalogData.Role
            : _enemyFactory?.GetData(enemyId)?.Role ?? string.Empty;
        return role.Contains("elite", StringComparison.OrdinalIgnoreCase)
            ? EnemyCategory.Elite
            : EnemyCategory.Horde;
    }

    private void OnBreachDistortionTriggered(float jitter)
    {
        if (_player is PlayerController player && GodotObject.IsInstanceValid(player))
            player.SetDirectorVisualJitter(jitter);
    }

    private async void OnWaveStarted(int wave, int enemyCount, int difficulty)
    {
        await BountyManager.Instance.RecordWaveReachedAsync(wave);
    }

    private async void OnPlayerParrySucceeded()
    {
        await BountyManager.Instance.RecordParryAsync();
        if (!await AchievementManager.Instance.RecordParryAsync())
            GD.PushError("[HordeMode] Parry achievement progress could not be saved.");
    }

    private void OnScoreChanged(int score, int points)
    {
        _scoreboard?.UpdateScore(score, _lastKill, _lootAndScoring?.ParryCount ?? 0);
    }

    private void RefreshBreachDirective()
    {
        if (_player is null || !GodotObject.IsInstanceValid(_player))
            _player = GetTree().GetFirstNodeInGroup("Player") as Node3D;
        float stability = _player is PlayerController player ? player.MentalStability : 1.0f;
        _currentDirective = (_breachDirector
            ?? throw new InvalidOperationException("Breach director is not initialized."))
            .Evaluate(stability);
        _swarmDensity?.SetRecommendedNearbyHordeUnits(
            _currentDirective.RecommendedNearbyHordeUnits);
        if (_player is PlayerController operatorPlayer)
            operatorPlayer.SetDirectorVisualJitter(_currentDirective.PhantomUiJitter);

        if (!IsWaveInProgress || _spawnedInWave == 0)
            return;

        UpdateWaveSpawnTarget();
    }

    private int CalculateWaveEnemyCount()
    {
        int baseCount = GetConfiguredBaseEnemyCount(CurrentWave);
        int eliteCount = GetConfiguredEliteCount(CurrentWave);
        int scheduledCount = baseCount + eliteCount;
        return Math.Min(MaximumWaveEnemyCount, Mathf.CeilToInt(
            scheduledCount *
            _currentDirective.SpawnPressureMultiplier *
            _dynamicSpawnMultiplier));
    }

    private static int GetConfiguredBaseEnemyCount(int wave)
    {
        return wave switch
        {
            <= 5 => 50,
            <= 10 => 60,
            <= 15 => 80,
            < DefaultTotalWaves => 100,
            DefaultTotalWaves => 30,
            _ => GetEnemyCountForWave(wave)
        };
    }

    private static int GetConfiguredEliteCount(int wave)
    {
        return wave switch
        {
            >= 6 and <= 10 => 1,
            >= 11 and <= 15 => 2,
            >= 16 and < DefaultTotalWaves => 3,
            DefaultTotalWaves => 1,
            _ => 0
        };
    }

    private void UpdateWaveSpawnTarget()
    {
        if (!IsWaveInProgress)
            return;

        int updatedWaveCount = CalculateWaveEnemyCount();
        bool spawnTargetIncreased = updatedWaveCount > _waveEnemyCount;
        _waveEnemyCount = Math.Max(_spawnedInWave, updatedWaveCount);
        _pendingEnemies = Math.Max(0, _waveEnemyCount - _spawnedInWave);
        if (spawnTargetIncreased && _pendingEnemies > 0)
            CallDeferred(nameof(SpawnWithinBudget));
    }

    private void UpdateSynapseTelemetry()
    {
        AIOrchestrator? orchestrator = AIOrchestrator.Instance;
        if (orchestrator is null)
            return;

        GlobalTelemetry telemetry = orchestrator.Telemetry;
        telemetry.ActiveEnemies = _activeEnemies.Count;
        telemetry.PlayerHealthPercentage = _player is PlayerController player &&
            GodotObject.IsInstanceValid(player) &&
            player.MaxHealth > 0.0f
                ? Mathf.Clamp(player.Health / player.MaxHealth, 0.0f, 1.0f)
                : 0.0f;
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

        string leaderRewardId = $"horde_leader_{CurrentWave}";
        GlobalManager.Instance.RecordPermanentBossRewardJson(GamePayloadJson.Serialize(
            new PermanentBossRewardPayload
            {
                Mode = "horde",
                BossId = BossEnemyId,
                RewardId = leaderRewardId,
                DefeatCount = _progress.DefeatedLeaderWaves.Count,
                HighestWave = CurrentWave,
                PassiveUpgradeId = GetLeaderUpgradeId(CurrentWave)
            }));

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
            EventBus.Instance.EmitHordePermanentBossRewardGranted(rewardJson);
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
        foreach (int leaderWave in _progress.DefeatedLeaderWaves)
        {
            GlobalManager.Instance.RecordPermanentBossRewardJson(GamePayloadJson.Serialize(
                new PermanentBossRewardPayload
                {
                    Mode = "horde",
                    BossId = BossEnemyId,
                    RewardId = $"horde_leader_{leaderWave}",
                    DefeatCount = _progress.DefeatedLeaderWaves.Count,
                    HighestWave = leaderWave,
                    PassiveUpgradeId = GetLeaderUpgradeId(leaderWave)
                }));
        }
        UpdateHordeHud();
    }

    private void PrewarmEnemyPools()
    {
        foreach (string enemyId in CombatArchetypes)
            PrewarmEnemyPool(enemyId, 4);
        PrewarmEnemyPool(BossEnemyId, 8);
    }

    private EnemyController AcquireEnemy(string enemyId)
    {
        ObjectPool<EnemyController> pool = GetEnemyPool(enemyId);
        return pool.Acquire();
    }

    private ObjectPool<EnemyController> GetEnemyPool(string enemyId)
    {
        if (_enemyPools.TryGetValue(enemyId, out ObjectPool<EnemyController>? existingPool))
            return existingPool;

        EnemyFactory factory = _enemyFactory
            ?? throw new InvalidOperationException("Enemy factory is not initialized.");
        ObjectPool<EnemyController>? pool = null;
        pool = new ObjectPool<EnemyController>(
            () =>
            {
                EnemyController enemy = (_catalogSpawnProfiles.TryGetValue(enemyId, out EnemyData? catalogData)
                    ? factory.Create(catalogData)
                    : factory.Create(enemyId))
                    ?? throw new InvalidOperationException($"EnemyFactory failed to create '{enemyId}'.");
                AttachPoolReturnHandler(enemy, pool
                    ?? throw new InvalidOperationException("Enemy pool factory ran before initialization."));
                return enemy;
            },
            enemy =>
            {
                if (!enemy.IsInsideTree())
                    return;
                enemy.ResetForPool();
                if (enemy is EliteColossus colossus)
                    colossus.ResetColossusState();
                enemy.SetPoolActive(true);
            },
            enemy =>
            {
                if (enemy.IsInsideTree())
                {
                    if (enemy is EliteColossus colossus)
                        colossus.SetColossusPoolActive(false);
                    enemy.SetPoolActive(false);
                }
            },
            maxRetained: MaximumRetainedEnemiesPerType);
        _enemyPools.Add(enemyId, pool);
        return pool;
    }

    private void PrewarmEnemyPool(string enemyId, int count)
    {
        ObjectPool<EnemyController> pool = GetEnemyPool(enemyId);
        EnemyFactory factory = _enemyFactory
            ?? throw new InvalidOperationException("Enemy factory is not initialized.");
        Node3D enemiesRoot = _enemiesRoot
            ?? throw new InvalidOperationException("Horde enemy root is not initialized.");
        for (int index = 0; index < count; index++)
        {
            EnemyController enemy = factory.Create(enemyId)
                ?? throw new InvalidOperationException($"EnemyFactory failed to prewarm '{enemyId}'.");
            AttachPoolReturnHandler(enemy, pool);
            enemiesRoot.AddChild(enemy);
            if (!pool.Retain(enemy))
                throw new InvalidOperationException($"Enemy pool '{enemyId}' could not retain its prewarmed instance.");
        }
    }

    private static void AttachPoolReturnHandler(
        EnemyController enemy,
        ObjectPool<EnemyController> pool)
    {
        enemy.PoolReturnHandler = released =>
        {
            if (!pool.Release(released))
                GD.PushWarning($"Horde enemy '{released.GetEnemyId()}' was returned to its pool more than once.");
        };
    }

    private void PauseForPermanentReward()
    {
        if (GetTree().Paused)
            return;
        GetTree().Paused = true;
        _pausedForPermanentReward = true;
    }

    private void OnHordeUpgradeApplied()
    {
        if (_pausedForPermanentReward)
        {
            GetTree().Paused = false;
            _pausedForPermanentReward = false;
        }
        UpdateHordeHud();
    }

    private static string GetLeaderUpgradeId(int wave)
    {
        int upgradeIndex = (wave / LeaderWaveInterval - 1) % PermanentUpgradeIds.Length;
        return PermanentUpgradeIds[upgradeIndex];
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

        _scoreboard = new HordeScoreboardController { Name = "ArcadeScoreboard" };
        layout.AddChild(_scoreboard);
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

        _extractionPanel = new PanelContainer
        {
            Visible = false,
            CustomMinimumSize = new Vector2(360.0f, 0.0f)
        };
        var extractionLayout = new VBoxContainer();
        extractionLayout.AddThemeConstantOverride("separation", 6);
        _extractionPanel.AddChild(extractionLayout);
        _extractionLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        extractionLayout.AddChild(_extractionLabel);

        var extractionButton = new Button { Text = "EXTRACT AND SECURE LOOT" };
        extractionButton.Pressed += OnExtractFromHorde;
        extractionLayout.AddChild(extractionButton);

        _riskButton = new Button { Text = $"RISK {RiskBonusWaves} MORE WAVES  //  x2 POINTS" };
        _riskButton.Pressed += OnContinueRiskRun;
        extractionLayout.AddChild(_riskButton);
        layout.AddChild(_extractionPanel);
        UiNavigation.ConfigureAllButtons(layer, _nextWaveButton);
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
        _player = player;
        if (player is PlayerController operatorPlayer)
        {
            operatorPlayer.Died += OnPlayerDied;
            operatorPlayer.ParrySucceeded += OnPlayerParrySucceeded;
            _mutatorManager?.ApplyToPlayer(operatorPlayer);
        }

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
        int lastWave = _riskRunActive ? _riskFinalWave : TotalWaves;
        int nextWave = Math.Min(CurrentWave + 1, lastWave);
        _statusLabel.Text =
            $"HORDE  {CurrentWave}/{lastWave}   ACTIVE {_activeEnemies.Count} " +
            $"(H {_swarmDensity?.ActiveNearbyHordeCount ?? 0}/{_swarmDensity?.MaximumNearbyHordeUnits ?? 60} nearby, {_activeEnemies.Count}/{_dynamicMaximumConcurrentEnemies} total; " +
            $"E {_swarmDensity?.ActiveElitesCount ?? 0}/3 B {_swarmDensity?.ActiveBossCount ?? 0}/1)   PENDING {_pendingEnemies}\n" +
            $"BEST {_progress.HighestWave}   SQUAD CAPACITY {_progress.SquadSize}/16   BOSS TOKENS {_progress.DefeatedBossMilestones.Count}";
        if (_nextWaveButton is not null)
        {
            _nextWaveButton.Text = CurrentWave >= lastWave
                ? "RUN COMPLETE"
                : $"START WAVE {nextWave}  ({_waveEnemyCount} HOSTILES)";
            _nextWaveButton.Disabled = _runEnded || _awaitingExtractionChoice ||
                IsWaveInProgress || CurrentWave >= lastWave;
        }
        if (_extractionPanel is not null)
            _extractionPanel.Visible = _awaitingExtractionChoice;
        if (_extractionLabel is not null)
        {
            bool baseLootPending = !_riskRunActive &&
                CurrentWave >= TotalWaves &&
                ((_lootAndScoring?.UnbankedPoints ?? 0) > 0 || _pendingScrapMaterial > 0);
            _extractionLabel.Text = _riskRunActive
                ? "Risk run complete. Secure your doubled points and remaining scrap before returning to the Hub."
                : baseLootPending
                    ? "The final wave reward is still unsaved. Extract to retry saving it before risking overtime."
                    : $"Wave {TotalWaves} cleared. Extract safely, or risk {RiskBonusWaves} extra waves for doubled points. Death costs half of overtime points and scrap.";
        }
        if (_riskButton is not null)
        {
            _riskButton.Disabled = _riskRunActive ||
                TotalWaves > MaximumWave - RiskBonusWaves ||
                (_lootAndScoring?.UnbankedPoints ?? 0) > 0 ||
                _pendingScrapMaterial > 0 ||
                _runEnded ||
                _completionSavePending;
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

    private readonly record struct EnemySpawnTracking(
        EnemyCategory Category,
        bool IsNearby);

    private void ValidateEnemyProfiles()
    {
        EnemyFactory factory = _enemyFactory
            ?? throw new InvalidOperationException("Enemy factory is not initialized.");
        foreach (string enemyId in CombatArchetypes)
        {
            if (factory.GetData(enemyId) is null)
                throw new InvalidOperationException($"Horde mode requires enemy profile '{enemyId}'.");
        }

        EnemyCatalogLoader catalog = EnemyCatalogLoader.Instance
            ?? throw new InvalidOperationException("Horde mode requires the enemy template catalog loader.");
        var templates = new List<EnemyData>(catalog.GetAllEnemies());
        templates.Sort((left, right) =>
            StringComparer.OrdinalIgnoreCase.Compare(left.Id, right.Id));
        if (templates.Count == 0)
            throw new InvalidOperationException("Horde mode requires at least one enemy template.");

        _catalogSpawnProfiles.Clear();
        _catalogEnemyIds = new string[templates.Count];
        for (int index = 0; index < templates.Count; index++)
        {
            EnemyData template = templates[index];
            string archetypeId = GetCombatArchetypeId(template.CatalogCategory);
            EnemyData archetype = factory.GetData(archetypeId)
                ?? throw new InvalidOperationException(
                    $"Enemy template '{template.Id}' requires combat archetype '{archetypeId}'.");

            var spawnProfile = new EnemyData
            {
                Id = template.Id,
                Name = template.Name,
                Health = template.Health,
                TemplateHitPoints = template.TemplateHitPoints,
                Damage = archetype.Damage,
                Speed = archetype.Speed,
                MovementProfile = archetype.MovementProfile,
                Role = archetype.Role,
                Behavior = archetype.Behavior,
                Weakness = template.WeakPoint,
                WeakPoint = template.WeakPoint,
                Blood = template.Blood,
                Spawn = template.Spawn,
                Loot = template.Loot,
                CatalogCategory = template.CatalogCategory,
                Biomes = archetype.Biomes,
                IK = archetype.IK,
                Drops = new EnemyDrops
                {
                    Items = template.Loot,
                    Scrap = archetype.Drops.Scrap,
                    Xp = archetype.Drops.Xp
                },
                SkinPalette = archetype.SkinPalette,
                ModelPath = archetype.ModelPath,
                Attack = archetype.Attack,
                PackSize = archetype.PackSize,
                AttackIntervalSeconds = archetype.AttackIntervalSeconds,
                MinAttackIntervalSeconds = archetype.MinAttackIntervalSeconds,
                MaxAttackIntervalSeconds = archetype.MaxAttackIntervalSeconds,
                BurstCount = archetype.BurstCount,
                BurstIntervalSeconds = archetype.BurstIntervalSeconds
            };

            _catalogEnemyIds[index] = spawnProfile.Id;
            _catalogSpawnProfiles.Add(spawnProfile.Id, spawnProfile);
        }
    }

    private static string GetCombatArchetypeId(string category) =>
        category switch
        {
            "01_cluster_hive" => "spore_crawler",
            "02_arachnophobia" => "predator_hunter",
            "03_thalassophobia" => "rift_stalker",
            "04_claustrophobia_doll" => "predator_basic",
            _ => throw new InvalidOperationException(
                $"Enemy template category '{category}' has no Horde combat archetype mapping.")
        };
}
