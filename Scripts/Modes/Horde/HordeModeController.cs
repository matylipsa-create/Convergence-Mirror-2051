using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using ConquerOfDarkness;
using ConquerOfDarkness.Core;
using ConquerOfDarkness.Data.DTOs;
using Convergence.Binders;
using Convergence.Combat;
using Convergence.Core;
using Convergence.Modes.Horde;
using Convergence.Player;
using Convergence.UI;
using Convergence.World;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Core.Pooling;
using Sinerys.Vision.Visuals.PointLineSystem;
using Sinerys.Vision.World;

namespace Sinerys.Vision.Modes.Horde;

public partial class HordeModeController : Node3D
{
    public const int MaximumWave = 1000;
    public const int VerticalSliceWaveCap = EncounterProfiles.HordeTotalWaves;
    public const int DefaultTotalWaves = EncounterProfiles.HordeTotalWaves;
    public const int MaximumConcurrentEnemies = 300;
    public const int MaximumSpawnsPerFrame = 2;
    public const int RiskBonusWaves = 5;
    public const int Wave100Milestone = 100;
    public const float MaximumDynamicSpawnMultiplier = 2.5f;
    public const float MinimumDynamicSpawnMultiplier = 0.5f;
    public const float RiskRewardMultiplier = 0.3f;
    public const int WaveDesignPeakEnemyCount = 50;
    public const int MaximumWaveEnemyQuota = 75;
    private const float NearbyHordeRadius = 32.0f;
    private const float NearbyHordeRadiusSquared = NearbyHordeRadius * NearbyHordeRadius;
    private const float DefaultSpawnDistance = 42.0f;
    private const float ClaustrophobicSpawnDistance = 18.0f;
    private const float CampMapSize = 120.0f;
    private const float CampPerimeterHeight = 4.0f;
    private const float CampPerimeterThickness = 1.5f;
    private const float CampBuildingSize = 18.0f;
    private const float CampBuildingHeight = 5.0f;
    private const float CampDoorWidth = 4.5f;
    private const float CampDoorClearHeight = 4.2f;
    private const float CampCorridorWidth = 4.5f;
    private const float CampPlazaSize = 44.0f;
    private const int MaximumRetainedEnemiesPerType = 12;
    private const int MaximumWaveEnemyCount = 3000;
    private const int PrewarmedEnemiesPerHordeArchetype = 2;
    private const int PrewarmedBossEnemies = 4;
    private const float MaximumSpawnMultiplier = 2.5f;
    private const float LodRefreshInterval = 0.25f;
    private const int PermanentBossInterval = 100;
    private const string CampFloorTexturePath = "res://Assets/lightweight/texture_08_64x64.png";
    private const float CampFloorUvScale = 20.0f;
    private const float CampFloorGridStrength = 0.85f;
    private const int LeaderWaveInterval = EncounterProfiles.HordeBossInterval;
    private const string BossEnemyId = EncounterProfiles.HordeSupportBossId;
    private const string ColossusEnemyId = EncounterProfiles.HordeFinalBossId;
    private static readonly StringName SpawnWithinBudgetDeferredMethod =
        new(nameof(SpawnWithinBudgetDeferred));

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

    private static readonly string[] HordeEnemySceneIds =
    {
        "predator_basic",
        "spore_crawler",
        "predator_hunter",
        "rift_stalker",
        BossEnemyId,
        ColossusEnemyId
    };

    private static readonly string[] PermanentUpgradeIds =
    {
        "vitality",
        "weapon_calibration",
        "field_training"
    };

    private readonly List<EnemyController> _activeEnemies = new(MaximumConcurrentEnemies);
    private readonly HordeCampaignDirector _campaignDirector = new();
    private readonly List<PerformanceHeldEnemy> _performanceHeldEnemies =
        new(ArtbinderRules.NormalEnemyLimit);
    private readonly SemaphoreSlim _materialGate = new(1, 1);
    private readonly GlobalTelemetry _lootTelemetry = new();
    private readonly Dictionary<string, ObjectPool<EnemyController>> _enemyPools =
        new(StringComparer.Ordinal);
    private readonly Dictionary<string, EnemyData> _catalogSpawnProfiles =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly List<Node3D> _defenses = new();
    private readonly Dictionary<EnemyController, EnemySpawnTracking> _spawnedCategories =
        new(MaximumConcurrentEnemies);
    private HordeProgressPayload _progress = new();
    private EnemyFactory? _enemyFactory;
    private string[] _catalogEnemyIds = Array.Empty<string>();
    private Node3D? _enemiesRoot;
    private Node3D? _player;
    private Action? _scheduledEnemyPrewarmCallback;
    private MeshInstance3D? _campFloorVisualSource;
    private StandardMaterial3D? _campFloorMaterial;
    private PlayerCenteredTerrainVisual? _campTerrainVisual;
    private MusicDirector? _musicDirector;
    private EnvironmentBinder? _environmentBinder;
    private SceneTree? _enemyPrewarmTree;
    private PackedScene? _hordePlayerScene;
    private Texture2D? _campFloorTexture;
    private PermanentHordeRewardPanel? _permanentRewardPanel;
    private HordeLootAndScoringSystem? _lootAndScoring;
    private HordeScoreboardController? _scoreboard;
    private PanelContainer? _extractionPanel;
    private Label? _extractionLabel;
    private Button? _riskButton;
    private HordeMutatorManager? _mutatorManager;
    private Label? _statusLabel;
    private Label? _waveCounterLabel;
    private Label? _aegisPresetLabel;
    private SymbiosisController? _symmetryController;
    private SwarmDensityManager? _swarmDensity;
    private BreachDirectorAI? _breachDirector;
    private P2PNetworkManager? _networkManager;
    private BreachDirective _currentDirective = new(1.0f, 40, false, 0.0f);
    private Button? _nextWaveButton;
    private StageIntroCard? _stageIntroCard;
    private int _pendingEnemies;
    private int _spawnedInWave;
    private int _waveEnemyCount;
    private int _nextFront;
    private bool _spawningEnabled;
    private bool _spawnQueued;
    private bool _completionSavePending;
    private bool _deathExitPending;
    private bool _deathFinalizationStarted;
    private bool _awaitingExtractionChoice;
    private bool _riskRunActive;
    private bool _runEnded;
    private bool _waveBossDefeated;
    private bool _wave100MilestoneStarted;
    private bool _wave100MilestoneRewardGranted;
    private bool _wave100MilestoneCompleted;
    private bool _pausedForPermanentReward;
    private string _lastKill = "--";
    private int _pendingScrapMaterial;
    private int _enemyDefeatsInFlight;
    private int _riskFinalWave;
    private int _enemyPrewarmIndex;
    private int _enemyScenePreloadIndex;
    private bool _campFloorTextureLoadRequested;
    private bool _firstBloodHandled;
    private float _lodRefreshTimer;
    private float _directorRefreshTimer;
    private float _claustrophobiaLevel;
    private float _dynamicSpawnMultiplier = 1.0f;
    private float _appliedDirectorVisualJitter = -1.0f;
    private int _dynamicMaximumConcurrentEnemies = MaximumConcurrentEnemies;
    private int _directorMaximumConcurrentEnemies = MaximumConcurrentEnemies;
    private int _performanceMaximumConcurrentEnemies = ArtbinderRules.NormalEnemyLimit;
    private int _nextSteeringStableId = 1;
    private CombatPatternBinder? _combatPatternBinder;
    private CombatPatternDecision _combatPatternDecision;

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

    [Export(PropertyHint.Range, "20,20,1")]
    public int TotalWaves { get; set; } = VerticalSliceWaveCap;

    public int CurrentWave { get; private set; }
    public string CurrentSliceBiomeId { get; private set; } = "pampa_mutada";
    public EnvironmentBinder? EnvironmentTransitions => _environmentBinder;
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
    public bool IsRiskRunActive => _riskRunActive;
    public bool IsAwaitingExtractionChoice => _awaitingExtractionChoice;
    public bool IsRunEnded => _runEnded;
    public int RiskFinalWave => _riskRunActive ? _riskFinalWave : TotalWaves;
    public int AttackFrontCount => AttackFronts.Length;
    public int DeployedDefenseCount => _defenses.Count;
    public bool IsWaveInProgress => CurrentWave > 0 &&
        (_pendingEnemies > 0 || _activeEnemies.Count > 0 || _performanceHeldEnemies.Count > 0);
    public HordeProgressPayload Progress => _progress;

    public void SetClaustrophobiaLevel(float level)
    {
        if (!float.IsFinite(level) || level is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(level));
        _claustrophobiaLevel = level;
    }

    public override void _Ready()
    {
        if (TotalWaves != VerticalSliceWaveCap)
            throw new InvalidOperationException(
                $"{nameof(TotalWaves)} must match the shared Horde encounter profile ({VerticalSliceWaveCap}).");

        _combatPatternBinder = AIOrchestrator.Instance?.CombatPatterns;
        AIOrchestrator.Instance?.Artbinder?.BindHordeController(this);
        GetNodeOrNull<AluvionDirectorAgent>("AluvionDirectorAgent")
            ?.BindHordeController(this);
        if (_combatPatternBinder is not null)
        {
            _combatPatternBinder.DecisionChanged -= OnCombatPatternDecisionChanged;
            _combatPatternBinder.DecisionChanged += OnCombatPatternDecisionChanged;
            _combatPatternDecision = _combatPatternBinder.CurrentDecision;
        }

        _musicDirector = GetNodeOrNull<MusicDirector>(
            "/root/Orchestrator/MusicManager/MusicDirector");
        if (_musicDirector is null)
            GD.PushWarning("[HordeMode] MusicDirector is unavailable; slice music transitions are disabled.");
        _progress = GamePayloadJson.Deserialize<HordeProgressPayload>(GlobalManager.Instance.HordeProgressJson);
        _progress.Validate();
        _lootAndScoring = new HordeLootAndScoringSystem { Name = "HordeLootAndScoringSystem" };
        AddChild(_lootAndScoring);
        _lootAndScoring.InitializeSynapse();
        _lootAndScoring.ScoreChanged -= OnScoreChanged;
        _lootAndScoring.ScoreChanged += OnScoreChanged;
        WaveStarted -= OnWaveStarted;
        WaveStarted += OnWaveStarted;
        WaveProgress -= OnWaveProgress;
        WaveProgress += OnWaveProgress;
        _mutatorManager = new HordeMutatorManager { Name = "HordeMutatorManager" };
        AddChild(_mutatorManager);
        _mutatorManager.RollMutator();
        BuildCampGeometry();
        _enemiesRoot = new Node3D { Name = "Enemies" };
        AddChild(_enemiesRoot);
        BuildHordeHud();
        _permanentRewardPanel = new PermanentHordeRewardPanel { Name = "PermanentRewardPanel" };
        _permanentRewardPanel.UpgradeApplied -= OnHordeUpgradeApplied;
        _permanentRewardPanel.UpgradeApplied += OnHordeUpgradeApplied;
        _permanentRewardPanel.RewardOpened -= PauseForPermanentReward;
        _permanentRewardPanel.RewardOpened += PauseForPermanentReward;
        AddChild(_permanentRewardPanel);
        _networkManager = P2PNetworkManager.Instance;
        if (_networkManager is not null)
        {
            _networkManager.ModeEventReceived -= OnModeEventReceived;
            _networkManager.ModeEventReceived += OnModeEventReceived;
        }
        _enemyFactory = new EnemyFactory();
        StartStaggeredEnemyPoolPrewarm();
    }

    public override void _ExitTree()
    {
        StopStaggeredEnemyPoolPrewarm();
        _spawningEnabled = false;
        if (_environmentBinder is not null)
        {
            if (AIOrchestrator.Instance is { } aiOrchestrator)
                aiOrchestrator.UnregisterAgent(_environmentBinder);
            else
                _environmentBinder.ShutdownSynapse();
            _environmentBinder = null;
        }
        if (_combatPatternBinder is not null)
            _combatPatternBinder.DecisionChanged -= OnCombatPatternDecisionChanged;
        _combatPatternBinder = null;
        AIOrchestrator.Instance?.Artbinder?.UnbindHordeController(this);
        WaveStarted -= OnWaveStarted;
        WaveProgress -= OnWaveProgress;
        _mutatorManager?.QueueFree();
        if (_lootAndScoring is not null)
            _lootAndScoring.ScoreChanged -= OnScoreChanged;
        _lootAndScoring?.ShutdownSynapse();
        if (_pausedForPermanentReward)
            GetTree().Paused = false;
        if (_permanentRewardPanel is not null &&
            GodotObject.IsInstanceValid(_permanentRewardPanel))
        {
            _permanentRewardPanel.UpgradeApplied -= OnHordeUpgradeApplied;
            _permanentRewardPanel.RewardOpened -= PauseForPermanentReward;
        }
        if (_musicDirector is not null && GodotObject.IsInstanceValid(_musicDirector))
            _musicDirector.ClearMoodOverride();
        if (_player is PlayerController player && GodotObject.IsInstanceValid(player))
        {
            player.Died -= OnPlayerDied;
            player.ParrySucceeded -= OnPlayerParrySucceeded;
        }
        if (_symmetryController is not null &&
            GodotObject.IsInstanceValid(_symmetryController))
        {
            _symmetryController.FormChanged -= OnPlayerFormChanged;
        }
        if (_networkManager is not null && GodotObject.IsInstanceValid(_networkManager))
            _networkManager.ModeEventReceived -= OnModeEventReceived;
        _networkManager = null;
        if (_breachDirector is not null)
            _breachDirector.DistortionTriggered -= OnBreachDistortionTriggered;
        foreach (EnemyController enemy in _activeEnemies)
        {
            if (GodotObject.IsInstanceValid(enemy))
            {
                enemy.Destroyed -= OnEnemyDestroyed;
                enemy.PoolReturnHandler = null;
                AIOrchestrator.Instance?.Artbinder?.ReleaseBossTextureBudget(enemy.GetInstanceId());
            }
        }
        foreach (PerformanceHeldEnemy heldEnemy in _performanceHeldEnemies)
        {
            EnemyController enemy = heldEnemy.Enemy;
            if (GodotObject.IsInstanceValid(enemy))
            {
                enemy.Destroyed -= OnEnemyDestroyed;
                enemy.PoolReturnHandler = null;
                AIOrchestrator.Instance?.Artbinder?.ReleaseBossTextureBudget(enemy.GetInstanceId());
            }
        }
        foreach (ObjectPool<EnemyController> pool in _enemyPools.Values)
        {
            pool.ReleaseAll();
            pool.ClearAvailable();
        }
        _enemyPools.Clear();
        _activeEnemies.Clear();
        _performanceHeldEnemies.Clear();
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
            QueueSpawnWithinBudget();
        }

        _lodRefreshTimer += (float)delta;
        if (_lodRefreshTimer < LodRefreshInterval)
            return;

        _lodRefreshTimer -= LodRefreshInterval;
        if (_player is null || !GodotObject.IsInstanceValid(_player))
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
            enemy.SetSteeringNeighbors(_activeEnemies);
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

        _directorMaximumConcurrentEnemies = maximumEnemies;
        RecalculateEnemyLimit();
    }

    public void SetPerformanceEnemyLimit(int maximumEnemies)
    {
        if (maximumEnemies < 1 || maximumEnemies > MaximumConcurrentEnemies)
            throw new ArgumentOutOfRangeException(nameof(maximumEnemies));

        _performanceMaximumConcurrentEnemies = maximumEnemies;
        RecalculateEnemyLimit();
    }

    private void RecalculateEnemyLimit()
    {
        _dynamicMaximumConcurrentEnemies = Math.Min(
            _directorMaximumConcurrentEnemies,
            _performanceMaximumConcurrentEnemies);

        while (_activeEnemies.Count > _dynamicMaximumConcurrentEnemies)
            ParkActiveEnemyForPerformance(_activeEnemies.Count - 1);

        RestorePerformanceHeldEnemiesWithinLimit();
    }

    private void ParkActiveEnemyForPerformance(int activeIndex)
    {
        EnemyController enemy = _activeEnemies[activeIndex];
        _activeEnemies.RemoveAt(activeIndex);
        bool isMythicBoss = enemy.IsInGroup(BreachAnomalyEffects.MythicBossGroup);
        if (isMythicBoss)
            enemy.RemoveFromGroup(BreachAnomalyEffects.MythicBossGroup);
        if (_spawnedCategories.TryGetValue(enemy, out EnemySpawnTracking tracking))
            _swarmDensity?.UnregisterSpawn(tracking.Category, tracking.IsNearby);

        AIOrchestrator.Instance?.Artbinder?.ReleaseBossTextureBudget(enemy.GetInstanceId());
        if (enemy is EliteColossus colossus)
            colossus.SetColossusPoolActive(false);
        enemy.SetPoolActive(false);
        _performanceHeldEnemies.Add(new PerformanceHeldEnemy(enemy, isMythicBoss));
    }

    private void RestorePerformanceHeldEnemiesWithinLimit()
    {
        while (_performanceHeldEnemies.Count > 0 &&
            _activeEnemies.Count < _dynamicMaximumConcurrentEnemies)
        {
            int heldIndex = _performanceHeldEnemies.Count - 1;
            PerformanceHeldEnemy heldEnemy = _performanceHeldEnemies[heldIndex];
            _performanceHeldEnemies.RemoveAt(heldIndex);
            EnemyController enemy = heldEnemy.Enemy;
            if (!GodotObject.IsInstanceValid(enemy))
                continue;

            if (enemy is EliteColossus colossus)
                colossus.SetColossusPoolActive(true);
            enemy.SetPoolActive(true);
            if (heldEnemy.IsMythicBoss)
                enemy.AddToGroup(BreachAnomalyEffects.MythicBossGroup);
            if (_spawnedCategories.TryGetValue(enemy, out EnemySpawnTracking tracking))
            {
                _swarmDensity?.RegisterSpawn(tracking.Category, tracking.IsNearby);
                if (tracking.Category == EnemyCategory.Boss)
                {
                    AIOrchestrator.Instance?.Artbinder?.TryReserveBossTextureBudget(
                        enemy.GetInstanceId(),
                        isBoss: true);
                }
            }
            _activeEnemies.Add(enemy);
        }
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
        (_lootAndScoring
            ?? throw new InvalidOperationException("Horde scoring system is not initialized."))
            .SetWaveScoreMultiplier(
                HordeLootAndScoringSystem.CalculateWaveScoreMultiplier(CurrentWave));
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
        string scheduledBossId = GetScheduledBossId(CurrentWave);
        bool isBossWave = !string.IsNullOrEmpty(scheduledBossId);
        if (CurrentWave == Wave100Milestone && !_wave100MilestoneStarted)
        {
            _wave100MilestoneStarted = true;
            EventBus.Instance.EmitHordeMilestoneStarted(CurrentWave);
        }
        EventBus.Instance.EmitHordePlanChanged(new HordeWavePlan(
            CurrentWave,
            _waveEnemyCount,
            CurrentSliceBiomeId,
            isBossWave,
            _campaignDirector.GetSendaIndex(CurrentWave)));

        if (isBossWave)
        {
            EmitSignal(SignalName.BossSpawned, CurrentWave, scheduledBossId);
            EventBus.Instance.EmitHordeBossSpawned(CurrentWave, scheduledBossId);
        }
        string introThreatId = isBossWave ? scheduledBossId : "horde";
        _stageIntroCard?.TryPlay(
            CurrentSliceBiomeId,
            introThreatId,
            "HORDE",
            background: null,
            silhouette: null,
            visor: null);
        UnlockMutagensForWave(CurrentWave);
        UpdateHordeHud();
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

    // Public so tests/tools can drive the same extraction decision the HUD
    // button drives; OnExtractFromHorde is the button callback.
    public void ExtractFromHorde() => OnExtractFromHorde();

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
            CurrentWave == Wave100Milestone &&
            _wave100MilestoneCompleted)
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

        ReturnToSSAlluvion();
    }

    private async void ReturnToSSAlluvion()
    {
        _awaitingExtractionChoice = false;
        _runEnded = true;
        await BountyManager.Instance.FlushPendingProgressAsync();
        TransitionToAlluvion();
    }

    private void TransitionToAlluvion()
    {
        Orchestrator.Instance?.ClearEncounterLatches();
        GlobalManager.Instance.OpenSSAlluvion();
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
        ReturnToSSAlluvion();
    }

    // Risk gate, shared by the HUD button and TryContinueRiskRun: the
    // extraction decision must be open, no save in flight, run not already
    // risky, the base run finished, within the supported wave ceiling, and
    // no unbanked loot left behind, except at the resolved wave-100
    // milestone where continuing deliberately keeps the current tranche at risk.
    // Substantive eligibility (everything except the open-panel flag),
    // used both right after the final-wave save — before the panel opens —
    // and by the gate below.
    public bool IsRiskRunEligible => !_completionSavePending &&
        !_runEnded &&
        !_riskRunActive &&
        CurrentWave >= TotalWaves &&
        CurrentWave > 0 &&
        TotalWaves <= MaximumWave - RiskBonusWaves &&
        ((_lootAndScoring?.UnbankedPoints ?? 0) <= 0 ||
            (CurrentWave == Wave100Milestone && _wave100MilestoneCompleted)) &&
        _pendingScrapMaterial <= 0;

    private bool CanContinueRiskRun(out string reason)
    {
        if (!_awaitingExtractionChoice) { reason = "no extraction decision open"; return false; }
        if (_completionSavePending) { reason = "reward save in flight"; return false; }
        if (_runEnded) { reason = "run already ended"; return false; }
        if (_riskRunActive) { reason = "risk run already active"; return false; }
        if (CurrentWave < TotalWaves) { reason = "base run not finished"; return false; }
        if (TotalWaves > MaximumWave - RiskBonusWaves) { reason = "risk waves exceed the supported maximum"; return false; }
        bool resolvedMilestone =
            CurrentWave == Wave100Milestone && _wave100MilestoneCompleted;
        if ((!resolvedMilestone && (_lootAndScoring?.UnbankedPoints ?? 0) > 0) ||
            _pendingScrapMaterial > 0)
        {
            reason = "unbanked loot pending (extract to bank it first)";
            return false;
        }
        reason = string.Empty;
        return true;
    }

    /// <summary>Risk continuation with an observable result (HUD button delegates here).</summary>
    public bool TryContinueRiskRun()
    {
        if (!CanContinueRiskRun(out string reason))
        {
            GD.PushWarning($"[HordeMode] Risk run refused: {reason}.");
            return false;
        }

        _awaitingExtractionChoice = false;
        _riskRunActive = true;
        _riskFinalWave = _wave100MilestoneCompleted
            ? MaximumWave
            : Wave100Milestone;
        UpdateHordeHud();
        bool started = StartNextWave();
        if (!started)
        {
            // Never strand the player: if the bonus wave could not start,
            // revert to the extraction decision so they can still bank out.
            _riskRunActive = false;
            _riskFinalWave = 0;
            _awaitingExtractionChoice = true;
            UpdateHordeHud();
            return false;
        }
        return true;
    }

    private void OnContinueRiskRun() => TryContinueRiskRun();

    private async Task<bool> TryBankRiskRunRewardAsync()
    {
        if (_pendingScrapMaterial > 0 &&
            !await FlushPendingScrapAsync(flushPartialStack: true))
        {
            return false;
        }

        int pointsToBank = _lootAndScoring?.UnbankedPoints ?? 0;
        int retainedPoints = (int)Math.Min(
            int.MaxValue,
            Math.Round(pointsToBank * (double)RiskRewardMultiplier));
        bool rewardGranted = await LootRewardManager.Instance.OnHordeWaveCompleted(
            CurrentWave,
            retainedPoints);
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
        ReturnToSSAlluvion();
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
        Node3D geometry = new() { Name = "CampMapGeometry" };
        AddChild(geometry);
        BoxMesh sharedBoxMesh = new() { Size = Vector3.One };

        StandardMaterial3D perimeterMaterial = new()
        {
            AlbedoColor = new Color(0.16f, 0.22f, 0.24f),
            Roughness = 1.0f
        };
        StandardMaterial3D rescueMaterial = new()
        {
            AlbedoColor = new Color(0.32f, 0.35f, 0.29f),
            Roughness = 1.0f
        };
        StandardMaterial3D resourceMaterial = new()
        {
            AlbedoColor = new Color(0.34f, 0.27f, 0.18f),
            Roughness = 1.0f
        };

        var ground = new StaticBody3D { Name = "CampGround" };
        ground.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(CampMapSize, 1.0f, CampMapSize) },
            Position = new Vector3(0.0f, -0.5f, 0.0f)
        });
        AddChild(ground);

        float mapHalfSize = CampMapSize * 0.5f;
        float perimeterCenter = mapHalfSize - CampPerimeterThickness * 0.5f;
        AddCampBox(
            geometry,
            "PerimeterNorth",
            new Vector3(0.0f, CampPerimeterHeight * 0.5f, -perimeterCenter),
            new Vector3(CampMapSize, CampPerimeterHeight, CampPerimeterThickness),
            perimeterMaterial,
            sharedBoxMesh);
        AddCampBox(
            geometry,
            "PerimeterSouth",
            new Vector3(0.0f, CampPerimeterHeight * 0.5f, perimeterCenter),
            new Vector3(CampMapSize, CampPerimeterHeight, CampPerimeterThickness),
            perimeterMaterial,
            sharedBoxMesh);
        AddCampBox(
            geometry,
            "PerimeterWest",
            new Vector3(-perimeterCenter, CampPerimeterHeight * 0.5f, 0.0f),
            new Vector3(CampPerimeterThickness, CampPerimeterHeight, CampMapSize),
            perimeterMaterial,
            sharedBoxMesh);
        AddCampBox(
            geometry,
            "PerimeterEast",
            new Vector3(perimeterCenter, CampPerimeterHeight * 0.5f, 0.0f),
            new Vector3(CampPerimeterThickness, CampPerimeterHeight, CampMapSize),
            perimeterMaterial,
            sharedBoxMesh);

        EncounterArenaBuilder.BuildClosedStructures(
            geometry,
            EncounterProfiles.Horde,
            sharedBoxMesh,
            rescueMaterial,
            resourceMaterial);

        // HordeCamp ships with no DirectionalLight3D and an empty (default
        // black) WorldEnvironment, so the shaded floor rendered pitch black.
        // Give the camp a cheap sun + ambient base (same values as the
        // SS Alluvion hub) so the floor and props stay legible under Boost60.
        AddChild(new DirectionalLight3D
        {
            Name = "CampSun",
            Rotation = new Vector3(-0.82f, 0.55f, 0.0f),
            LightEnergy = 1.15f
        });
        _campFloorMaterial = BuildCampFloorMaterial();
        _campFloorVisualSource = new MeshInstance3D
        {
            Name = "CampFloorVisualSource",
            Position = new Vector3(0.0f, 0.01f, 0.0f),
            Mesh = new PlaneMesh { Size = new Vector2(120.0f, 120.0f) },
            MaterialOverride = _campFloorMaterial
        };
        AddChild(_campFloorVisualSource);

        // Keep the 44m square boss plaza open; the extraction marker is visual only.
        AddBox("ExtractionPoint", new Vector3(0.0f, 0.1f, 10.0f),
            new Vector3(6.0f, 0.2f, 4.0f), Colors.Cyan, false);
        AddPerimeterTurrets();
        BuildAttackFrontGeometry();
        BuildEscapeZiplineGeometry();
        BuildCampPointLineGeometry();
    }

    private static void BuildVipRescueBuilding(
        Node3D parent,
        BoxMesh sharedBoxMesh,
        StandardMaterial3D material)
    {
        const float centerX = -39.0f;
        const float centerZ = 14.0f;
        float halfBuilding = CampBuildingSize * 0.5f;
        float wallCenterOffset = halfBuilding - 0.3f;

        Node3D building = new() { Name = "VIPRescueDefenseBuilding" };
        parent.AddChild(building);

        AddCampBox(
            building,
            "VIPWestWall",
            new Vector3(centerX - wallCenterOffset, CampBuildingHeight * 0.5f, centerZ),
            new Vector3(0.6f, CampBuildingHeight, CampBuildingSize),
            material,
            sharedBoxMesh);
        AddCampBox(
            building,
            "VIPNorthWall",
            new Vector3(centerX, CampBuildingHeight * 0.5f, centerZ + wallCenterOffset),
            new Vector3(CampBuildingSize, CampBuildingHeight, 0.6f),
            material,
            sharedBoxMesh);
        AddCampBox(
            building,
            "VIPSouthWall",
            new Vector3(centerX, CampBuildingHeight * 0.5f, centerZ - wallCenterOffset),
            new Vector3(CampBuildingSize, CampBuildingHeight, 0.6f),
            material,
            sharedBoxMesh);
        AddDoorWall(
            building,
            "VIPEastEntrance",
            new Vector3(centerX + wallCenterOffset, 0.0f, centerZ),
            alongX: false,
            CampBuildingSize,
            CampBuildingHeight,
            0.6f,
            CampDoorWidth,
            CampDoorClearHeight,
            material,
            sharedBoxMesh);

        AddDoorWall(
            building,
            "VIPInteriorPassage",
            new Vector3(centerX, 0.0f, centerZ),
            alongX: false,
            CampBuildingSize - 0.6f,
            3.8f,
            0.35f,
            CampCorridorWidth,
            3.5f,
            material,
            sharedBoxMesh);

        AddCorridorWallsAlongX(
            parent,
            "VIPPlazaCorridor",
            -30.0f,
            -CampPlazaSize * 0.5f,
            centerZ,
            CampCorridorWidth,
            material,
            sharedBoxMesh);
    }

    private static void BuildResourceRiskBuilding(
        Node3D parent,
        BoxMesh sharedBoxMesh,
        StandardMaterial3D material)
    {
        const float centerX = 39.0f;
        const float centerZ = -14.0f;
        float halfBuilding = CampBuildingSize * 0.5f;
        float wallCenterOffset = halfBuilding - 0.3f;

        Node3D building = new() { Name = "ResourceRiskBuilding" };
        parent.AddChild(building);

        AddCampBox(
            building,
            "ResourceEastWall",
            new Vector3(centerX + wallCenterOffset, CampBuildingHeight * 0.5f, centerZ),
            new Vector3(0.6f, CampBuildingHeight, CampBuildingSize),
            material,
            sharedBoxMesh);
        AddCampBox(
            building,
            "ResourceNorthWall",
            new Vector3(centerX, CampBuildingHeight * 0.5f, centerZ + wallCenterOffset),
            new Vector3(CampBuildingSize, CampBuildingHeight, 0.6f),
            material,
            sharedBoxMesh);
        AddDoorWall(
            building,
            "ResourceWestEntrance",
            new Vector3(centerX - wallCenterOffset, 0.0f, centerZ),
            alongX: false,
            CampBuildingSize,
            CampBuildingHeight,
            0.6f,
            CampDoorWidth,
            CampDoorClearHeight,
            material,
            sharedBoxMesh);
        AddDoorWall(
            building,
            "ResourceSouthEntrance",
            new Vector3(centerX, 0.0f, centerZ - wallCenterOffset),
            alongX: true,
            CampBuildingSize,
            CampBuildingHeight,
            0.6f,
            CampDoorWidth,
            CampDoorClearHeight,
            material,
            sharedBoxMesh);
        AddDoorWall(
            building,
            "ResourceInteriorPassage",
            new Vector3(centerX, 0.0f, centerZ),
            alongX: true,
            CampBuildingSize - 0.6f,
            3.8f,
            0.35f,
            CampCorridorWidth,
            3.5f,
            material,
            sharedBoxMesh);

        AddCorridorWallsAlongX(
            parent,
            "ResourcePlazaCorridor",
            CampPlazaSize * 0.5f,
            30.0f,
            centerZ,
            CampCorridorWidth,
            material,
            sharedBoxMesh);
        AddCorridorWallsAlongZ(
            parent,
            "ResourceSideCorridor",
            centerX,
            -38.0f,
            -23.0f,
            CampCorridorWidth,
            material,
            sharedBoxMesh);
    }

    private static void AddDoorWall(
        Node3D parent,
        string name,
        Vector3 center,
        bool alongX,
        float length,
        float wallHeight,
        float thickness,
        float openingWidth,
        float openingHeight,
        StandardMaterial3D material,
        BoxMesh sharedBoxMesh)
    {
        if (openingWidth <= 0.0f || openingWidth >= length ||
            openingHeight <= 0.0f || openingHeight >= wallHeight)
        {
            throw new ArgumentOutOfRangeException(nameof(openingWidth), "Door opening must fit inside the wall.");
        }

        float segmentLength = (length - openingWidth) * 0.5f;
        Vector3 along = alongX ? Vector3.Right : Vector3.Forward;
        Vector3 segmentSize = alongX
            ? new Vector3(segmentLength, wallHeight, thickness)
            : new Vector3(thickness, wallHeight, segmentLength);
        Vector3 wallCenter = center + Vector3.Up * (wallHeight * 0.5f);
        Vector3 segmentOffset = along * (openingWidth * 0.5f + segmentLength * 0.5f);

        AddCampBox(parent, $"{name}Left", wallCenter - segmentOffset, segmentSize, material, sharedBoxMesh);
        AddCampBox(parent, $"{name}Right", wallCenter + segmentOffset, segmentSize, material, sharedBoxMesh);

        float lintelHeight = wallHeight - openingHeight;
        Vector3 lintelSize = alongX
            ? new Vector3(openingWidth, lintelHeight, thickness)
            : new Vector3(thickness, lintelHeight, openingWidth);
        Vector3 lintelCenter = center + Vector3.Up * (openingHeight + lintelHeight * 0.5f);
        AddCampBox(parent, $"{name}Lintel", lintelCenter, lintelSize, material, sharedBoxMesh);
    }

    private static void AddCorridorWallsAlongX(
        Node3D parent,
        string name,
        float startX,
        float endX,
        float centerZ,
        float width,
        StandardMaterial3D material,
        BoxMesh sharedBoxMesh)
    {
        float length = Mathf.Abs(endX - startX);
        float centerX = (startX + endX) * 0.5f;
        float wallThickness = 0.3f;
        float wallHeight = 2.4f;
        float sideOffset = width * 0.5f + wallThickness * 0.5f;
        Vector3 size = new(length, wallHeight, wallThickness);
        AddCampBox(
            parent,
            $"{name}North",
            new Vector3(centerX, wallHeight * 0.5f, centerZ + sideOffset),
            size,
            material,
            sharedBoxMesh);
        AddCampBox(
            parent,
            $"{name}South",
            new Vector3(centerX, wallHeight * 0.5f, centerZ - sideOffset),
            size,
            material,
            sharedBoxMesh);
    }

    private static void AddCorridorWallsAlongZ(
        Node3D parent,
        string name,
        float centerX,
        float startZ,
        float endZ,
        float width,
        StandardMaterial3D material,
        BoxMesh sharedBoxMesh)
    {
        float length = Mathf.Abs(endZ - startZ);
        float centerZ = (startZ + endZ) * 0.5f;
        float wallThickness = 0.3f;
        float wallHeight = 2.4f;
        float sideOffset = width * 0.5f + wallThickness * 0.5f;
        Vector3 size = new(wallThickness, wallHeight, length);
        AddCampBox(
            parent,
            $"{name}East",
            new Vector3(centerX + sideOffset, wallHeight * 0.5f, centerZ),
            size,
            material,
            sharedBoxMesh);
        AddCampBox(
            parent,
            $"{name}West",
            new Vector3(centerX - sideOffset, wallHeight * 0.5f, centerZ),
            size,
            material,
            sharedBoxMesh);
    }

    private static void AddCampBox(
        Node3D parent,
        string name,
        Vector3 center,
        Vector3 size,
        StandardMaterial3D material,
        BoxMesh sharedBoxMesh)
    {
        var body = new StaticBody3D { Name = name, Position = center };
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = size }
        });
        body.AddChild(new MeshInstance3D
        {
            Name = "Visual",
            Mesh = sharedBoxMesh,
            Scale = size,
            MaterialOverride = material
        });
        parent.AddChild(body);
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

        RestorePerformanceHeldEnemiesWithinLimit();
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
            enemy.SetSteeringStableId(_nextSteeringStableId++);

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
                AIOrchestrator.Instance?.Artbinder?.TryReserveBossTextureBudget(
                    enemy.GetInstanceId(),
                    isBoss: true);
            }
            _enemiesRoot.AddChild(enemy);
            enemy.ApplyCombatPatternDecision(_combatPatternDecision);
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
        if (_pendingEnemies == 0 &&
            _activeEnemies.Count == 0 &&
            _performanceHeldEnemies.Count == 0 &&
            _enemyDefeatsInFlight == 0)
            CompleteCurrentWave();
    }

    private void QueueSpawnWithinBudget()
    {
        if (_spawnQueued || !_spawningEnabled)
            return;

        _spawnQueued = true;
        CallDeferred(SpawnWithinBudgetDeferredMethod);
    }

    private void SpawnWithinBudgetDeferred()
    {
        _spawnQueued = false;
        SpawnWithinBudget();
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

                string scheduledBossId = GetScheduledBossId(CurrentWave);
                bool leaderDefeated = !string.IsNullOrEmpty(scheduledBossId) &&
                    enemy.GetEnemyId() == scheduledBossId;
                bool isLastHit = _pendingEnemies == 0 &&
                    _activeEnemies.Count == 1 &&
                    _performanceHeldEnemies.Count == 0;
                _lastKill = enemy.GetEnemyId();
                Vector3 deathPosition = enemy.GlobalPosition;
                if (isLastHit)
                {
                    (_player as PlayerController)?.TriggerLastHitFeedback();
                    enemy.PlayImpactSfx();
                }
                enemy.Destroyed -= OnEnemyDestroyed;
                _activeEnemies.RemoveAt(index);
                AIOrchestrator.Instance?.Artbinder?.ReleaseBossTextureBudget(enemy.GetInstanceId());
                if (_spawnedCategories.Remove(enemy, out EnemySpawnTracking tracking))
                    _swarmDensity?.UnregisterSpawn(tracking.Category, tracking.IsNearby);
                enemy.RemoveFromGroup(BreachAnomalyEffects.MythicBossGroup);
                (_lootAndScoring
                    ?? throw new InvalidOperationException("Horde scoring system is not initialized."))
                    .OnEnemyKilled(100, deathPosition);
                Orchestrator orchestrator = Orchestrator.Instance
                    ?? throw new InvalidOperationException("Horde combat requires the presentation orchestrator.");
                int killerId = _player is PlayerController player
                    ? (int)(player.GetInstanceId() & ushort.MaxValue)
                    : 0;
                if (!orchestrator.EnqueueCombatDeath(
                        (int)(enemy.GetInstanceId() & ushort.MaxValue),
                        killerId,
                        isLastHit,
                        Math.Clamp(CurrentWave, 0, byte.MaxValue),
                        leaderDefeated))
                {
                    GD.PushError("[HordeMode] Combat presentation queue is full; kill feedback was dropped.");
                }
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
                    if (CurrentWave == Wave100Milestone &&
                        !_wave100MilestoneRewardGranted)
                    {
                        _wave100MilestoneRewardGranted = true;
                        int scoreBonus = (_lootAndScoring
                            ?? throw new InvalidOperationException(
                                "Horde scoring system is not initialized."))
                            .GrantWave100MilestoneReward(deathPosition);
                        _wave100MilestoneCompleted = true;
                        EventBus.Instance.EmitHordeMilestoneResolved(
                            CurrentWave,
                            scoreBonus);
                    }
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
            RestorePerformanceHeldEnemiesWithinLimit();
            if (_spawningEnabled && _pendingEnemies > 0)
                QueueSpawnWithinBudget();
            if (_spawningEnabled &&
                _pendingEnemies == 0 &&
                _activeEnemies.Count == 0 &&
                _performanceHeldEnemies.Count == 0)
                QueueSpawnWithinBudget();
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
        await BountyManager.Instance.FlushPendingProgressAsync();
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
        else if (finalRiskWave &&
            !(CurrentWave == Wave100Milestone && _wave100MilestoneCompleted))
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
            Orchestrator.Instance?.ClearEncounterLatches();
            await FinalizePlayerDeathAsync();
            return;
        }
        Orchestrator.Instance?.ClearEncounterLatches();
        ApplySliceTransition(CurrentWave);
        EmitSignal(SignalName.WaveCompleted, CurrentWave);
        EventBus.Instance.EmitHordeWaveCompleted(CurrentWave);
        if (CurrentWave == TotalWaves && !_runEnded)
        {
            // The reward is already banked here. Extraction is a CHOICE,
            // not a forced exit: offer extract vs risk-bonus waves, and
            // only auto-return when the bonus is unavailable (ceiling or
            // unsaved loot). See OpenExtractionDecision/TryContinueRiskRun.
            if (rewardGranted && scrapSaved && !IsRiskRunEligible)
            {
                ReturnToSSAlluvion();
                return;
            }
            OpenExtractionDecision();
        }
        else if (riskBonusWave && finalRiskWave)
        {
            if (rewardGranted)
            {
                _riskRunActive = false;
                if (CurrentWave == Wave100Milestone && _wave100MilestoneCompleted)
                {
                    OpenExtractionDecision();
                }
                else
                {
                    ReturnToSSAlluvion();
                    return;
                }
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
        await BountyManager.Instance.FlushPendingProgressAsync();
        int lostPoints = _lootAndScoring?.UnbankedPoints ?? 0;
        await _materialGate.WaitAsync();
        try
        {
            _pendingScrapMaterial = 0;
        }
        finally
        {
            _materialGate.Release();
        }
        if (lostPoints > 0)
            GD.Print($"[HordeMode] Wipe discarded {lostPoints} unbanked Horde points; banked loot was preserved.");

        _completionSavePending = false;
        UpdateHordeHud();
        TransitionToAlluvion();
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
        if (CurrentWave == Wave100Milestone && spawnIndex == 0)
            return ColossusEnemyId;

        string scheduledBossId = GetScheduledBossId(CurrentWave);
        if (scheduledBossId == ColossusEnemyId &&
            spawnIndex >= GetConfiguredBaseEnemyCount(CurrentWave))
        {
            return scheduledBossId;
        }
        if (!string.IsNullOrEmpty(scheduledBossId) &&
            scheduledBossId != ColossusEnemyId &&
            spawnIndex == 0)
        {
            return scheduledBossId;
        }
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
            return (CurrentWave == DefaultTotalWaves && TotalWaves == DefaultTotalWaves) ||
                CurrentWave == Wave100Milestone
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
        ApplyDirectorVisualJitter(jitter);
    }

    private void ApplyDirectorVisualJitter(float jitter)
    {
        if (_player is not PlayerController player ||
            !GodotObject.IsInstanceValid(player) ||
            Mathf.IsEqualApprox(_appliedDirectorVisualJitter, jitter))
        {
            return;
        }

        player.SetDirectorVisualJitter(jitter);
        _appliedDirectorVisualJitter = jitter;
    }

    private void OnWaveProgress(int wave, int spawned, int total, int active)
    {
        UpdateHordeHud();
    }

    private void OnCombatPatternDecisionChanged(CombatPatternDecision decision)
    {
        _combatPatternDecision = decision;
        foreach (EnemyController enemy in _activeEnemies)
        {
            if (GodotObject.IsInstanceValid(enemy))
                enemy.ApplyCombatPatternDecision(decision);
        }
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
            _player = null;
        float stability = _player is PlayerController player ? player.MentalStability : 1.0f;
        _currentDirective = (_breachDirector
            ?? throw new InvalidOperationException("Breach director is not initialized."))
            .Evaluate(stability);
        _swarmDensity?.SetRecommendedNearbyHordeUnits(
            _currentDirective.RecommendedNearbyHordeUnits);
        ApplyDirectorVisualJitter(_currentDirective.PhantomUiJitter);

        if (!IsWaveInProgress || _spawnedInWave == 0)
            return;

        UpdateWaveSpawnTarget();
    }

    private int CalculateWaveEnemyCount()
    {
        if (CurrentWave == Wave100Milestone)
            return 1;

        int baseCount = GetConfiguredBaseEnemyCount(CurrentWave);
        int eliteCount = GetConfiguredEliteCount(CurrentWave);
        int scheduledCount = baseCount + eliteCount;
        return Math.Min(
            MaximumWaveEnemyQuota,
            Math.Min(MaximumWaveEnemyCount, Mathf.CeilToInt(
                scheduledCount *
                _currentDirective.SpawnPressureMultiplier *
                _dynamicSpawnMultiplier)));
    }

    internal static int GetConfiguredBaseEnemyCount(int wave)
    {
        if (wave == Wave100Milestone)
            return 1;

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
        _waveEnemyCount = Math.Max(_spawnedInWave, Math.Min(updatedWaveCount, MaximumWaveEnemyQuota));
        _pendingEnemies = Math.Max(0, _waveEnemyCount - _spawnedInWave);
        if (spawnTargetIncreased && _pendingEnemies > 0)
            QueueSpawnWithinBudget();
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

    private void StartStaggeredEnemyPoolPrewarm()
    {
        SceneTree tree = GetTree();
        _enemyPrewarmTree = tree;
        _enemyPrewarmIndex = 0;
        _enemyScenePreloadIndex = 0;

        Error playerRequest = ResourceLoader.LoadThreadedRequest(
            "res://Scenes/Player/Player.tscn",
            "PackedScene",
            useSubThreads: true);
        if (playerRequest != Error.Ok && playerRequest != Error.Busy)
        {
            throw new InvalidOperationException(
                $"Could not start Horde player scene load (error: {playerRequest}).");
        }
        Error textureRequest = ResourceLoader.LoadThreadedRequest(
            CampFloorTexturePath,
            "Texture2D",
            useSubThreads: true);
        _campFloorTextureLoadRequested =
            textureRequest == Error.Ok || textureRequest == Error.Busy;
        if (!_campFloorTextureLoadRequested)
            GD.PushWarning($"[HordeMode] Could not start floor texture load (error: {textureRequest}); using flat albedo.");

        ScheduleEnemyPrewarmCallback(LoadBreachDirectorRulesAfterTransitionFrame);
    }

    private void LoadBreachDirectorRulesAfterTransitionFrame()
    {
        SceneTree? tree = _enemyPrewarmTree;
        if (tree is null)
            return;

        UnscheduleEnemyPrewarmCallback(LoadBreachDirectorRulesAfterTransitionFrame);
        if (!IsInsideTree())
        {
            StopStaggeredEnemyPoolPrewarm();
            return;
        }

        BreachDirectorRulesDto breachRules =
            new SpecializedDataMasterLoader().LoadBreachDirectorRules();
        _swarmDensity = new SwarmDensityManager { Name = "SwarmDensityManager" };
        _swarmDensity.Configure(breachRules);
        AddChild(_swarmDensity);
        _breachDirector = new BreachDirectorAI { Name = "BreachDirectorAI" };
        _breachDirector.Configure(breachRules);
        _breachDirector.DistortionTriggered -= OnBreachDistortionTriggered;
        _breachDirector.DistortionTriggered += OnBreachDistortionTriggered;
        AddChild(_breachDirector);
        ScheduleEnemyPrewarmCallback(LoadEnemyCatalogAfterTransitionFrame);
    }

    private void LoadEnemyCatalogAfterTransitionFrame()
    {
        SceneTree? tree = _enemyPrewarmTree;
        if (tree is null)
            return;

        UnscheduleEnemyPrewarmCallback(LoadEnemyCatalogAfterTransitionFrame);
        if (!IsInsideTree())
        {
            _enemyPrewarmTree = null;
            return;
        }

        EnemyFactory factory = _enemyFactory
            ?? throw new InvalidOperationException("Enemy factory is not initialized.");
        factory.LoadEnemyCatalog();
        ScheduleEnemyPrewarmCallback(LoadBossCatalogAfterTransitionFrame);
    }

    private void LoadBossCatalogAfterTransitionFrame()
    {
        SceneTree? tree = _enemyPrewarmTree;
        if (tree is null)
            return;

        UnscheduleEnemyPrewarmCallback(LoadBossCatalogAfterTransitionFrame);
        if (!IsInsideTree())
        {
            StopStaggeredEnemyPoolPrewarm();
            return;
        }

        (_enemyFactory
            ?? throw new InvalidOperationException("Enemy factory is not initialized."))
            .LoadBossCatalog();
        ValidateEnemyProfiles();
        ScheduleEnemyPrewarmCallback(PollHordeResources);
    }

    private void PollHordeResources()
    {
        SceneTree? tree = _enemyPrewarmTree;
        if (tree is null)
            return;
        if (tree is not null)
            tree.ProcessFrame -= PollHordeResources;
        _scheduledEnemyPrewarmCallback = null;
        if (!IsInsideTree())
        {
            StopStaggeredEnemyPoolPrewarm();
            return;
        }

        if (_hordePlayerScene is null)
        {
            ResourceLoader.ThreadLoadStatus playerStatus =
                ResourceLoader.LoadThreadedGetStatus("res://Scenes/Player/Player.tscn");
            if (playerStatus == ResourceLoader.ThreadLoadStatus.InProgress)
            {
                ScheduleEnemyPrewarmCallback(PollHordeResources);
                return;
            }
            if (playerStatus != ResourceLoader.ThreadLoadStatus.Loaded ||
                ResourceLoader.LoadThreadedGet("res://Scenes/Player/Player.tscn") is not PackedScene loadedPlayerScene)
            {
                throw new InvalidOperationException(
                    $"Horde player scene threaded load failed (status: {playerStatus}).");
            }
            _hordePlayerScene = loadedPlayerScene;
        }

        if (_campFloorTextureLoadRequested && _campFloorTexture is null)
        {
            ResourceLoader.ThreadLoadStatus textureStatus =
                ResourceLoader.LoadThreadedGetStatus(CampFloorTexturePath);
            if (textureStatus == ResourceLoader.ThreadLoadStatus.InProgress)
            {
                ScheduleEnemyPrewarmCallback(PollHordeResources);
                return;
            }
            if (textureStatus == ResourceLoader.ThreadLoadStatus.Loaded)
            {
                _campFloorTexture = ResourceLoader.LoadThreadedGet(CampFloorTexturePath) as Texture2D;
                _campFloorTextureLoadRequested = false;
                if (_campFloorTexture is null)
                {
                    GD.PushWarning(
                        $"[HordeMode] Lightweight floor texture '{CampFloorTexturePath}' is not a Texture2D; using flat albedo.");
                }
            }
            else
            {
                _campFloorTextureLoadRequested = false;
                GD.PushWarning(
                    $"[HordeMode] Lightweight floor texture '{CampFloorTexturePath}' failed to load; using flat albedo.");
            }
        }

        if (_campFloorTexture is not null && _campFloorMaterial is not null)
            _campFloorMaterial.AlbedoTexture = _campFloorTexture;

        PackedScene playerScene = _hordePlayerScene
            ?? throw new InvalidOperationException("Horde player scene was not loaded.");
        BuildPlayerSquad(playerScene);
        _campTerrainVisual = PlayerCenteredTerrainVisual.Attach(
            this,
            _player,
            CampFloorGridStrength,
            _campFloorVisualSource
                ?? throw new InvalidOperationException("Horde camp floor visual was not initialized."));
        InitializeEnvironmentBinder();
        ScheduleEnemyPrewarmCallback(PreloadNextEnemyScene);
    }

    private void PreloadNextEnemyScene()
    {
        SceneTree? tree = _enemyPrewarmTree;
        if (tree is null)
            return;
        UnscheduleEnemyPrewarmCallback(PreloadNextEnemyScene);
        if (!IsInsideTree())
        {
            StopStaggeredEnemyPoolPrewarm();
            return;
        }

        if (_enemyScenePreloadIndex >= HordeEnemySceneIds.Length)
        {
            ScheduleEnemyPrewarmCallback(PrewarmNextEnemy);
            return;
        }

        EnemyFactory factory = _enemyFactory
            ?? throw new InvalidOperationException("Enemy factory is not initialized.");
        if (factory.TryPreload(HordeEnemySceneIds[_enemyScenePreloadIndex]))
            _enemyScenePreloadIndex++;

        ScheduleEnemyPrewarmCallback(PreloadNextEnemyScene);
    }

    private void PrewarmNextEnemy()
    {
        SceneTree? tree = _enemyPrewarmTree;
        if (tree is null)
            return;
        UnscheduleEnemyPrewarmCallback(PrewarmNextEnemy);
        if (!IsInsideTree())
        {
            StopStaggeredEnemyPoolPrewarm();
            return;
        }

        int hordePrewarmCount = CombatArchetypes.Length * PrewarmedEnemiesPerHordeArchetype;
        int totalPrewarmCount = hordePrewarmCount + PrewarmedBossEnemies;
        if (_enemyPrewarmIndex >= totalPrewarmCount)
        {
            ScheduleEnemyPrewarmCallback(StartWaveAfterEnemyPrewarm);
            return;
        }

        string enemyId = _enemyPrewarmIndex < hordePrewarmCount
            ? CombatArchetypes[_enemyPrewarmIndex / PrewarmedEnemiesPerHordeArchetype]
            : BossEnemyId;
        PrewarmEnemyPool(enemyId, 1);
        _enemyPrewarmIndex++;
        if (_enemyPrewarmIndex == totalPrewarmCount)
        {
            ScheduleEnemyPrewarmCallback(StartWaveAfterEnemyPrewarm);
        }
        else
            ScheduleEnemyPrewarmCallback(PrewarmNextEnemy);
    }

    private void StartWaveAfterEnemyPrewarm()
    {
        SceneTree? tree = _enemyPrewarmTree;
        if (tree is not null)
            UnscheduleEnemyPrewarmCallback(StartWaveAfterEnemyPrewarm);
        if (tree is not null)
        {
            _enemyPrewarmTree = null;
        }

        if (IsInsideTree() && CurrentWave == 0)
            StartNextWave();
    }

    private void StopStaggeredEnemyPoolPrewarm()
    {
        if (_enemyPrewarmTree is null)
            return;

        if (_scheduledEnemyPrewarmCallback is { } callback)
        {
            _enemyPrewarmTree.ProcessFrame -= callback;
            _scheduledEnemyPrewarmCallback = null;
        }
        _enemyPrewarmTree = null;
    }

    private void ScheduleEnemyPrewarmCallback(Action callback)
    {
        SceneTree tree = _enemyPrewarmTree
            ?? throw new InvalidOperationException("Enemy prewarm has no active SceneTree.");
        if (_scheduledEnemyPrewarmCallback is not null)
            throw new InvalidOperationException("An enemy prewarm callback is already scheduled.");

        _scheduledEnemyPrewarmCallback = callback;
        tree.ProcessFrame += callback;
    }

    private void UnscheduleEnemyPrewarmCallback(Action callback)
    {
        if (_scheduledEnemyPrewarmCallback != callback)
            return;

        SceneTree? tree = _enemyPrewarmTree;
        _scheduledEnemyPrewarmCallback = null;
        if (tree is not null)
            tree.ProcessFrame -= callback;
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

    internal static string GetScheduledBossId(int wave)
    {
        if (wave == Wave100Milestone)
            return ColossusEnemyId;
        if (wave > DefaultTotalWaves && wave % LeaderWaveInterval == 0)
            return BossEnemyId;

        EncounterProfile profile = EncounterProfiles.Horde;
        return wave < 1 || wave > profile.WaveCount
            ? string.Empty
            : EncounterProfiles.BossForWave(profile, wave);
    }

    private void BuildHordeHud()
    {
        var layer = new CanvasLayer { Name = "HordeHud" };
        AddChild(layer);
        var statusPanel = new PanelContainer
        {
            Position = new Vector2(18.0f, 18.0f),
            CustomMinimumSize = new Vector2(430.0f, 0.0f)
        };
        layer.AddChild(statusPanel);
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 6);
        statusPanel.AddChild(layout);

        _statusLabel = new Label
        {
            CustomMinimumSize = new Vector2(400.0f, 42.0f),
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        layout.AddChild(_statusLabel);
        _waveCounterLabel = new Label
        {
            CustomMinimumSize = new Vector2(400.0f, 30.0f),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        layout.AddChild(_waveCounterLabel);
        _aegisPresetLabel = new Label
        {
            CustomMinimumSize = new Vector2(400.0f, 26.0f),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        layout.AddChild(_aegisPresetLabel);
        _nextWaveButton = new Button { Text = "START NEXT WAVE" };
        _nextWaveButton.Pressed += StartWaveFromHud;
        layout.AddChild(_nextWaveButton);

        var scorePanel = new PanelContainer
        {
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            OffsetLeft = -370.0f,
            OffsetTop = 18.0f,
            OffsetRight = -18.0f,
            CustomMinimumSize = new Vector2(352.0f, 0.0f)
        };
        layer.AddChild(scorePanel);
        _scoreboard = new HordeScoreboardController
        {
            Name = "ArcadeScoreboard",
            CustomMinimumSize = new Vector2(330.0f, 92.0f)
        };
        scorePanel.AddChild(_scoreboard);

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

        _riskButton = new Button
        {
            Text = $"RETIRE AFTER {RiskBonusWaves} MORE WAVES  //  x0.3 RETENTION",
            Visible = false
        };
        _riskButton.Pressed += OnContinueRiskRun;
        extractionLayout.AddChild(_riskButton);
        layout.AddChild(_extractionPanel);

        _stageIntroCard = new StageIntroCard { Name = "StageIntroCard" };
        AddChild(_stageIntroCard);
        UiNavigation.ConfigureAllButtons(layer, _nextWaveButton);
        UpdateHordeHud();
    }

    private void BuildPlayerSquad(PackedScene playerScene)
    {
        if (playerScene.Instantiate() is not Node3D player)
            throw new InvalidOperationException("The player scene root must be a Node3D.");
        player.Name = "HordePlayer";
        player.Position = new Vector3(0.0f, 0.0f, 4.0f);
        AddChild(player);
        _player = player;
        if (player is PlayerController operatorPlayer)
        {
            operatorPlayer.Died -= OnPlayerDied;
            operatorPlayer.Died += OnPlayerDied;
            operatorPlayer.ParrySucceeded -= OnPlayerParrySucceeded;
            operatorPlayer.ParrySucceeded += OnPlayerParrySucceeded;
            _mutatorManager?.ApplyToPlayer(operatorPlayer);
        }

        _symmetryController = player.GetNodeOrNull<SymbiosisController>("SymbiosisController")
            ?? throw new InvalidOperationException(
                "Horde mode requires the player's SymbiosisController.");
        _symmetryController.FormChanged -= OnPlayerFormChanged;
        _symmetryController.FormChanged += OnPlayerFormChanged;
        UpdateAegisPresetLabel();
    }

    private void StartWaveFromHud()
    {
        StartNextWave();
        UpdateHordeHud();
    }

    private void ApplySliceTransition(int completedWave)
    {
        EnvironmentBinder environmentBinder = _environmentBinder
            ?? throw new InvalidOperationException("Horde environment binder is not initialized.");
        EnvironmentDecision decision = environmentBinder.ProcessWaveCompleted(completedWave);
        if (decision.ShouldApply)
            CurrentSliceBiomeId = environmentBinder.CurrentBiomeId;

    }

    private void InitializeEnvironmentBinder()
    {
        StandardMaterial3D tileMaterial = _campFloorMaterial
            ?? throw new InvalidOperationException("Horde camp floor material is not initialized.");
        MeshInstance3D tileVisual = _campFloorVisualSource
            ?? throw new InvalidOperationException("Horde camp floor visual is not initialized.");
        PlayerCenteredTerrainVisual terrainVisual = _campTerrainVisual
            ?? throw new InvalidOperationException("Horde terrain visual is not initialized.");
        WorldEnvironment worldEnvironment =
            GetTree().CurrentScene?.GetNodeOrNull<WorldEnvironment>("WorldEnvironment")
            ?? GetNodeOrNull<WorldEnvironment>("HordeWorldEnvironment")
            ?? CreateHordeWorldEnvironment();

        AIOrchestrator? aiOrchestrator = AIOrchestrator.Instance;
        _environmentBinder = new EnvironmentBinder { Name = EnvironmentBinder.AgentId };
        _environmentBinder.Configure(
            tileMaterial,
            tileVisual,
            terrainVisual,
            worldEnvironment,
            GetViewport().GetCamera3D(),
            _musicDirector,
            aiOrchestrator?.MusicBinder,
            aiOrchestrator?.ImmersionDirector);
        AddChild(_environmentBinder);
        if (aiOrchestrator is not null)
            aiOrchestrator.RegisterAgent(_environmentBinder);
        else
            _environmentBinder.InitializeSynapse();
    }

    private WorldEnvironment CreateHordeWorldEnvironment()
    {
        // A bare WorldEnvironment defaults to a black background with no
        // ambient light, which is what left the camp floor pitch black.
        // Provide a readable base (hub values) that EnvironmentBinder then
        // animates per 5-wave block (background color + fog).
        var environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color(0.10f, 0.16f, 0.20f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color(0.35f, 0.55f, 0.54f),
            AmbientLightEnergy = 0.7f,
            TonemapMode = Godot.Environment.ToneMapper.Linear
        };
        var worldEnvironment = new WorldEnvironment
        {
            Name = "HordeWorldEnvironment",
            Environment = environment
        };
        AddChild(worldEnvironment);
        return worldEnvironment;
    }

    private static StandardMaterial3D BuildCampFloorMaterial()
    {
        // Brighter blue-grey base (was 0.13/0.18/0.23, near-black unlit) with
        // the lightweight 64x64 checker as tint variation. The readable grid
        // itself is drawn by PlayerCenteredTerrainVisual's procedural lines
        // (grid_strength below): the low-contrast checker alone washed out
        // at gameplay distance. Uv1Scale feeds the shader's uv_scale, and
        // PlayerCenteredTerrainVisual copies AlbedoColor/AlbedoTexture, so
        // EnvironmentBinder ground-color transitions keep working unchanged.
        var material = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.30f, 0.40f, 0.48f),
            Roughness = 1.0f,
            Uv1Scale = new Vector3(CampFloorUvScale, CampFloorUvScale, 1.0f)
        };
        return material;
    }

    private void UpdateHordeHud()
    {
        if (_statusLabel is null)
            return;
        int lastWave = Math.Max(TotalWaves, _riskFinalWave);
        int nextWave = Math.Min(CurrentWave + 1, lastWave);
        _statusLabel.Text =
            $"HORDE  {CurrentWave}/{lastWave}   ACTIVE {_activeEnemies.Count}/{_dynamicMaximumConcurrentEnemies}   PENDING {_pendingEnemies}\n" +
            $"NEARBY {_swarmDensity?.ActiveNearbyHordeCount ?? 0}/{_swarmDensity?.MaximumNearbyHordeUnits ?? 60}   " +
            $"ELITES {_swarmDensity?.ActiveElitesCount ?? 0}/3   BOSS {_swarmDensity?.ActiveBossCount ?? 0}/1   " +
            $"BEST {_progress.HighestWave}   TOKENS {_progress.DefeatedBossMilestones.Count}";

        if (_waveCounterLabel is not null)
            _waveCounterLabel.Text = $"WAVE {CurrentWave}/{lastWave}";
        UpdateAegisPresetLabel();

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
                !(CurrentWave == Wave100Milestone && _wave100MilestoneCompleted) &&
                ((_lootAndScoring?.UnbankedPoints ?? 0) > 0 || _pendingScrapMaterial > 0);
            _extractionLabel.Text =
                !_riskRunActive &&
                CurrentWave == Wave100Milestone &&
                _wave100MilestoneCompleted
                    ? $"Wave {Wave100Milestone} milestone cleared. Extract to bank x{RiskRewardMultiplier:0.1} or continue to wave {MaximumWave}; a wipe loses the unbanked tranche."
                    : _riskRunActive
                        ? "Risk run complete. Secure the configured x0.3 retention before returning to SS Alluvion."
                        : baseLootPending
                            ? "The wave reward is still unsaved. Extract to retry saving it before returning to SS Alluvion."
                            : $"Vertical slice complete: {TotalWaves} waves. Extract to SS Alluvion or continue to wave {Wave100Milestone} (x{RiskRewardMultiplier:0.1} retention).";
        }
        if (_riskButton is not null)
        {
            // Same gate as TryContinueRiskRun (CanContinueRiskRun) so the
            // button state always matches what the handler would accept.
            _riskButton.Disabled = !CanContinueRiskRun(out _);
            _riskButton.Visible = !_riskRunActive && CurrentWave >= TotalWaves;
            _riskButton.Text = _wave100MilestoneCompleted
                ? $"CONTINUE TO WAVE {MaximumWave}"
                : $"CONTINUE TO WAVE {Wave100Milestone}";
        }
    }

    private void OnPlayerFormChanged(int formState, float height, float speed)
    {
        UpdateAegisPresetLabel();
    }

    private void UpdateAegisPresetLabel()
    {
        if (_aegisPresetLabel is null || _symmetryController is null)
            return;

        string presetName = _symmetryController.AegisPresetName;
        if (_player is PlayerController player &&
            player.IsFusedWithAegis &&
            player.CurrentAegisController is { } aegis)
        {
            presetName = aegis.CurrentPilotPresetName;
        }

        _aegisPresetLabel.Text = $"AEGIS {presetName}";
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

    private readonly record struct PerformanceHeldEnemy(
        EnemyController Enemy,
        bool IsMythicBoss);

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
