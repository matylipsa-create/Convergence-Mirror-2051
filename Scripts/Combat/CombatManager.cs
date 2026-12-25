using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConquerOfDarkness;
using ConquerOfDarkness.Core;
using Convergence.Core;
using Convergence.Binders;
using Convergence.Combat;
using Convergence.Modes.Horde;
using Sinerys.Vision.Campaign;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Resilience;
using Sinerys.Vision.Core.Payloads;

namespace Sinerys.Vision.Combat
{
    public enum CombatPhase
    {
        WaitingForPortal,
        PortalOpening,
        WaveIncoming,
        WaveActive,
        WaveCleared,
        MissionComplete,
        MissionFailed
    }

    public class WaveData
    {
        public int WaveNumber { get; set; }
        public List<string> EnemyTypes { get; set; } = new();
        public int EnemyCount { get; set; }
        public float SpawnInterval { get; set; } = 1.0f;
        public string BossId { get; set; } = "";
    }

    public partial class CombatManager : Node
    {
        private static CombatManager? _instance;
        private GlobalManager? _globalManager;
        private readonly ConquerOfDarkness.EnemyFactory _enemyFactory = new();
        private readonly List<EnemyController> _activeEnemies = new();
        private readonly Vector3[] _campaignSpawnOffsets =
        {
            new(12.0f, 0.0f, 0.0f),
            new(-12.0f, 0.0f, 0.0f),
            new(0.0f, 0.0f, 12.0f),
            new(0.0f, 0.0f, -12.0f)
        };
        private CombatPatternBinder? _combatPatternBinder;
        private CombatPatternDecision _combatPatternDecision;
        private HordeLootAndScoringSystem? _lootAndScoringSystem;
        public static CombatManager Instance =>
            _instance is { } instance && GodotObject.IsInstanceValid(instance)
                ? instance
                : throw new InvalidOperationException("CombatManager is not initialized.");

        [Signal] public delegate void PhaseChangedEventHandler(int phase);
        [Signal] public delegate void WaveStartedEventHandler(int waveNumber, int enemyCount);
        [Signal] public delegate void WaveClearedEventHandler(int waveNumber);
        [Signal] public delegate void EnemyKilledEventHandler(string enemyType);
        [Signal] public delegate void LeaderSpawnedEventHandler(int wave, string enemyId);
        [Signal] public delegate void LeaderDefeatedEventHandler(string payloadJson);
        [Signal] public delegate void PortalOpenedEventHandler(Vector3 position);
        [Signal] public delegate void CombatCompleteEventHandler(bool success);

        private void RecordLeaderReward(string enemyType)
        {
            int missionId = GlobalManager.Instance.CurrentMissionIndex;
            string rewardId = $"campaign_leader_{missionId}_{CurrentWave}";
            var reward = new PermanentBossRewardPayload
            {
                Mode = "campaign",
                BossId = enemyType,
                RewardId = rewardId,
                DefeatCount = 1,
                PassiveUpgradeId = "weapon_calibration"
            };
            reward.Validate();
            GlobalManager.Instance.RecordPermanentBossRewardJson(GamePayloadJson.Serialize(reward));
            EmitSignal(SignalName.LeaderDefeated, GamePayloadJson.Serialize(reward));
        }

        public CombatPhase CurrentPhase { get; private set; } = CombatPhase.WaitingForPortal;
        public int CurrentWave { get; private set; } = 0;
        public int TotalWaves { get; private set; } = 3;
        public int EnemiesRemaining { get; private set; } = 0;
        public int EnemiesKilledThisWave { get; private set; } = 0;
        public EncounterProfile CurrentEncounterProfile { get; private set; }

        private List<WaveData> _waves = new();
        private float _waveTimer = 0f;
        private float _spawnTimer = 0f;
        private readonly CircuitBreaker _spawnCircuitBreaker = new("combat-enemy-spawn");
        private Action? _spawnPendingEnemyAction;
        private SceneTree? _bossPreloadTree;
        private bool _campaignPreloadFrameSubscribed;
        private string _pendingEnemyType = string.Empty;
        private string[] _campaignPreloadIds = Array.Empty<string>();
        private int _campaignPreloadIndex;
        private bool _campaignPreloadPending;
        private bool _spawnCircuitOpenReported;
        private int _missionStartingScore;
        private bool _missionResultHandled;
        private string _currentWaveBossId = string.Empty;
        private bool _waveBossSpawned;
        private int _nextCampaignSpawnOffset;

        public override void _EnterTree()
        {
            if (_instance is not null && _instance != this && GodotObject.IsInstanceValid(_instance))
            {
                GD.PushError("[CombatManager] A duplicate instance was rejected.");
                QueueFree();
                return;
            }

            _instance = this;
        }

        public override void _Ready()
        {
            if (_instance != this)
                return;

            _spawnPendingEnemyAction = SpawnPendingEnemy;
            _globalManager = GetNode<GlobalManager>("/root/GlobalManager");
            _globalManager.StateChanged += OnStateChanged;
            _combatPatternBinder = AIOrchestrator.Instance?.CombatPatterns;
            if (_combatPatternBinder is not null)
            {
                _combatPatternBinder.DecisionChanged += OnCombatPatternDecisionChanged;
                _combatPatternDecision = _combatPatternBinder.CurrentDecision;
            }
            if (_globalManager.CurrentState == GameState.Combat)
                InitializeCombat(_globalManager.CurrentMissionIndex);
            GD.Print("[CombatManager] Ready — Serious Sam-style portal combat system.");
        }

        public override void _ExitTree()
        {
            StopCampaignBossPreload();
            if (_combatPatternBinder is not null)
                _combatPatternBinder.DecisionChanged -= OnCombatPatternDecisionChanged;
            _combatPatternBinder = null;
            if (_globalManager is not null && GodotObject.IsInstanceValid(_globalManager))
                _globalManager.StateChanged -= OnStateChanged;
            _enemyFactory.Dispose();
            if (_instance == this)
                _instance = null;
        }

        private void OnStateChanged(GameState newState, GameState oldState)
        {
            if (newState == GameState.Combat)
            {
                if (oldState != GameState.Paused)
                    InitializeCombat(GlobalManager.Instance.CurrentMissionIndex);
            }
            else if (newState != GameState.Paused &&
                     oldState is (GameState.Combat or GameState.Paused))
                CleanupCombat();
        }

        public void InitializeCombat(int missionIndex)
        {
            StopCampaignBossPreload();
            var mission = JSONSyncManager.Instance?.GetMission(missionIndex);
            if (mission == null) return;
            CurrentEncounterProfile = EncounterProfiles.CampaignMission(
                mission.BossId,
                mission.WaveCount);
            StartCampaignEncounterPreload(mission);

            TotalWaves = mission.WaveCount;
            int difficulty = GlobalManager.Instance.CampaignDifficulty;
            CurrentWave = 0;
            ClearActiveEnemies();
            _waves.Clear();
            _waveTimer = 0.0f;
            _spawnTimer = 0.0f;
            _nextCampaignSpawnOffset = 0;
            EnemiesRemaining = 0;
            EnemiesKilledThisWave = 0;
            _currentWaveBossId = string.Empty;
            _waveBossSpawned = false;
            _missionStartingScore = GlobalManager.Instance.PlayerScore;
            _missionResultHandled = false;
            Orchestrator.Instance?.ClearEncounterLatches();

            for (int i = 0; i < TotalWaves; i++)
            {
                _waves.Add(new WaveData
                {
                    WaveNumber = i + 1,
                    EnemyTypes = mission.EnemyTypes,
                    EnemyCount = (5 + i * 3) * difficulty,
                    SpawnInterval = Mathf.Max(0.2f, (1.5f - i * 0.2f) / Mathf.Sqrt(difficulty)),
                    BossId = EncounterProfiles.BossForWave(CurrentEncounterProfile, i + 1)
                });
            }

            SetPhase(CombatPhase.PortalOpening);
            GD.Print($"[CombatManager] Mission {missionIndex + 1} initialized — {TotalWaves} waves.");
        }

        private void StartCampaignEncounterPreload(MissionData mission)
        {
            _enemyFactory.LoadCatalog();
            HashSet<string> ids = new(StringComparer.Ordinal);
            foreach (string enemyType in mission.EnemyTypes)
            {
                if (string.IsNullOrWhiteSpace(enemyType))
                    throw new InvalidDataException("Campaign mission contains an empty enemy type.");
                if (_enemyFactory.GetData(enemyType) is null)
                    throw new InvalidDataException(
                        $"Campaign enemy profile '{enemyType}' is missing from the shared catalog.");
                ids.Add(enemyType);
            }

            if (!string.IsNullOrEmpty(CurrentEncounterProfile.SupportBossId) &&
                CurrentEncounterProfile.BossInterval > 0 &&
                TotalWaves >= CurrentEncounterProfile.BossInterval)
            {
                ids.Add(CurrentEncounterProfile.SupportBossId);
            }
            if (!string.IsNullOrEmpty(CurrentEncounterProfile.FixedBossId))
            {
                if (_enemyFactory.GetData(CurrentEncounterProfile.FixedBossId) is null)
                    throw new InvalidDataException(
                        $"Campaign boss profile '{CurrentEncounterProfile.FixedBossId}' is missing from the shared catalog.");
                ids.Add(CurrentEncounterProfile.FixedBossId);
            }

            _campaignPreloadIds = ids.ToArray();
            Array.Sort(_campaignPreloadIds, StringComparer.Ordinal);
            _campaignPreloadIndex = 0;
            _campaignPreloadPending = _campaignPreloadIds.Length > 0;
            if (!_campaignPreloadPending)
                return;

            SceneTree tree = GetTree();
            _bossPreloadTree = tree;
            ScheduleCampaignPreloadFrame(tree);
        }

        private void AdvanceCampaignBossPreload()
        {
            SceneTree? tree = _bossPreloadTree;
            if (tree is null)
                return;

            UnscheduleCampaignPreloadFrame(tree);
            if (!IsInsideTree())
            {
                StopCampaignBossPreload();
                return;
            }

            if (_campaignPreloadIndex < _campaignPreloadIds.Length)
            {
                string enemyId = _campaignPreloadIds[_campaignPreloadIndex];
                if (_enemyFactory.TryPreload(enemyId))
                    _campaignPreloadIndex++;
            }
            else
            {
                _campaignPreloadPending = false;
                _bossPreloadTree = null;
                return;
            }

            ScheduleCampaignPreloadFrame(tree);
        }

        private void ScheduleCampaignPreloadFrame(SceneTree tree)
        {
            if (_campaignPreloadFrameSubscribed)
                throw new InvalidOperationException("Campaign preload callback is already scheduled.");

            _campaignPreloadFrameSubscribed = true;
            tree.ProcessFrame += AdvanceCampaignBossPreload;
        }

        private void UnscheduleCampaignPreloadFrame(SceneTree tree)
        {
            if (!_campaignPreloadFrameSubscribed)
                return;

            _campaignPreloadFrameSubscribed = false;
            tree.ProcessFrame -= AdvanceCampaignBossPreload;
        }

        private void StopCampaignBossPreload()
        {
            if (_bossPreloadTree is not null && _campaignPreloadFrameSubscribed)
            {
                _bossPreloadTree.ProcessFrame -= AdvanceCampaignBossPreload;
                _campaignPreloadFrameSubscribed = false;
            }
            _bossPreloadTree = null;
            _campaignPreloadPending = false;
            _campaignPreloadIds = Array.Empty<string>();
            _campaignPreloadIndex = 0;
        }

        public void SetPhase(CombatPhase phase)
        {
            CurrentPhase = phase;
            EmitSignal(SignalName.PhaseChanged, (int)phase);
            GD.Print($"[CombatManager] Phase → {phase}");
        }

        public override void _Process(double delta)
        {
            GlobalManager globalManager = _globalManager
                ?? throw new InvalidOperationException("CombatManager is not connected to GlobalManager.");
            if (globalManager.CurrentState != GameState.Combat ||
                SceneTransitionManager.Instance.IsTransitioning)
            {
                return;
            }

            switch (CurrentPhase)
            {
                case CombatPhase.PortalOpening:
                    if (_campaignPreloadPending)
                        break;
                    _waveTimer += (float)delta;
                    if (_waveTimer >= 2.0f)
                    {
                        _waveTimer = 0f;
                        EmitSignal(SignalName.PortalOpened, Vector3.Zero);
                        StartNextWave();
                    }
                    break;

                case CombatPhase.WaveIncoming:
                    _waveTimer += (float)delta;
                    if (_waveTimer >= 1.5f)
                    {
                        _waveTimer = 0f;
                        SetPhase(CombatPhase.WaveActive);
                    }
                    break;

                case CombatPhase.WaveActive:
                    _spawnTimer += (float)delta;
                    if (CurrentWave - 1 < _waves.Count)
                    {
                        WaveData wave = _waves[CurrentWave - 1];
                        if (_spawnTimer >= wave.SpawnInterval && EnemiesKilledThisWave + _activeEnemies.Count < wave.EnemyCount)
                        {
                            if (wave.EnemyTypes.Count == 0)
                            {
                                GD.PushError("[CombatManager] Cannot spawn a wave with no configured enemy types.");
                                SetPhase(CombatPhase.MissionFailed);
                                EmitSignal(SignalName.CombatComplete, false);
                                FinishMission(false);
                                break;
                            }

                            string enemyType;
                            if (!_waveBossSpawned && !string.IsNullOrEmpty(wave.BossId))
                            {
                                enemyType = wave.BossId;
                                _waveBossSpawned = true;
                            }
                            else
                            {
                                enemyType = wave.EnemyTypes[GD.RandRange(0, wave.EnemyTypes.Count - 1)];
                            }
                            _pendingEnemyType = enemyType;
                            Action spawnPendingEnemy = _spawnPendingEnemyAction
                                ?? throw new InvalidOperationException("Enemy spawn action is not initialized.");
                            if (_spawnCircuitBreaker.TryExecute(spawnPendingEnemy, out Exception? failure))
                            {
                                _spawnTimer = 0f;
                                _spawnCircuitOpenReported = false;
                            }
                            else if (failure is not null)
                            {
                                GD.PushError($"[CombatManager] Enemy spawn failed: {failure.Message}");
                            }
                            else if (_spawnCircuitBreaker.State == CircuitState.Open && !_spawnCircuitOpenReported)
                            {
                                _spawnCircuitOpenReported = true;
                                GD.PushError(
                                    $"[CombatManager] Enemy spawn circuit is open for {_spawnCircuitBreaker.ResetTimeoutSeconds:0.##} seconds.");
                            }
                        }
                    }
                    if (EnemiesRemaining == 0 && EnemiesKilledThisWave >= GetCurrentWaveTarget())
                    {
                        SetPhase(CombatPhase.WaveCleared);
                        EmitSignal(SignalName.WaveCleared, CurrentWave);
                    }
                    break;

                case CombatPhase.WaveCleared:
                    _waveTimer += (float)delta;
                    if (_waveTimer >= 3.0f)
                    {
                        _waveTimer = 0f;
                        if (CurrentWave >= TotalWaves)
                        {
                            SetPhase(CombatPhase.MissionComplete);
                            EmitSignal(SignalName.CombatComplete, true);
                            FinishMission(true);
                        }
                        else
                        {
                            SetPhase(CombatPhase.PortalOpening);
                        }
                    }
                    break;
            }
        }

        private int GetCurrentWaveTarget()
        {
            if (CurrentWave - 1 < 0 || CurrentWave - 1 >= _waves.Count) return 0;
            return _waves[CurrentWave - 1].EnemyCount;
        }

        private void StartNextWave()
        {
            CurrentWave++;
            if (CurrentWave - 1 >= _waves.Count) return;
            var wave = _waves[CurrentWave - 1];
            EnemiesKilledThisWave = 0;
            EnemiesRemaining = wave.EnemyCount;
            _currentWaveBossId = wave.BossId;
            _waveBossSpawned = false;
            SetPhase(CombatPhase.WaveIncoming);
            EmitSignal(SignalName.WaveStarted, wave.WaveNumber, wave.EnemyCount);
            GD.Print($"[CombatManager] Wave {wave.WaveNumber}/{TotalWaves} — {wave.EnemyCount} enemies.");
            if (!string.IsNullOrEmpty(_currentWaveBossId))
                EmitSignal(SignalName.LeaderSpawned, wave.WaveNumber, _currentWaveBossId);
        }

        private void SpawnEnemy(string enemyType)
        {
            EnemyController enemy = _enemyFactory.Create(enemyType)
                ?? throw new InvalidOperationException(
                    $"Campaign enemy profile '{enemyType}' could not be instantiated.");
            Node3D sceneRoot = GetTree().CurrentScene as Node3D
                ?? throw new InvalidOperationException("Campaign combat requires a 3D mission scene.");
            enemy.Destroyed += OnCampaignEnemyDestroyed;
            sceneRoot.AddChild(enemy);

            Vector3 origin = GetTree().GetFirstNodeInGroup("Player") is Node3D player
                ? player.GlobalPosition
                : Vector3.Zero;
            Vector3 offset = _campaignSpawnOffsets[_nextCampaignSpawnOffset];
            _nextCampaignSpawnOffset = (_nextCampaignSpawnOffset + 1) % _campaignSpawnOffsets.Length;
            enemy.GlobalPosition = origin + offset;
            enemy.ApplyCombatPatternDecision(_combatPatternDecision);
            _activeEnemies.Add(enemy);
            EnemiesRemaining = GetCurrentWaveTarget() - EnemiesKilledThisWave;
            GD.Print($"[CombatManager] Spawned {enemyType} — active: {_activeEnemies.Count}");
        }

        private void SpawnPendingEnemy() => SpawnEnemy(_pendingEnemyType);

        private void OnCampaignEnemyDestroyed()
        {
            for (int index = _activeEnemies.Count - 1; index >= 0; index--)
            {
                EnemyController enemy = _activeEnemies[index];
                if (!GodotObject.IsInstanceValid(enemy) || enemy.CurrentHealth > 0.0f)
                    continue;

                enemy.Destroyed -= OnCampaignEnemyDestroyed;
                _activeEnemies.RemoveAt(index);
                ProcessCampaignKill(enemy.GetEnemyId(), enemy.GlobalPosition, enemy.GetInstanceId());
            }
        }

        public void KillEnemy(string enemyType)
        {
            ProcessCampaignKill(enemyType, Vector3.Zero, 0);
        }

        private void ProcessCampaignKill(string enemyType, Vector3 deathPosition, ulong actorInstanceId)
        {
            EnemiesKilledThisWave = Math.Min(GetCurrentWaveTarget(), EnemiesKilledThisWave + 1);
            EnemiesRemaining = Math.Max(0, GetCurrentWaveTarget() - EnemiesKilledThisWave);
            EmitSignal(SignalName.EnemyKilled, enemyType);
            HordeLootAndScoringSystem scoring = _lootAndScoringSystem
                ?? throw new InvalidOperationException(
                    "Campaign combat has no shared loot and scoring system bound.");
            int previousScore = scoring.CurrentScore;
            scoring.OnEnemyKilled(100, deathPosition);
            GlobalManager.Instance.PlayerScore += scoring.CurrentScore - previousScore;

            int killerId = GetTree().GetFirstNodeInGroup("Player") is Node player
                ? (int)(player.GetInstanceId() & ushort.MaxValue)
                : 0;
            bool isBoss = string.Equals(enemyType, _currentWaveBossId, StringComparison.Ordinal);
            Orchestrator orchestrator = Orchestrator.Instance
                ?? throw new InvalidOperationException("Campaign combat requires the presentation orchestrator.");
            if (!orchestrator.EnqueueCombatDeath(
                    (int)(actorInstanceId & ushort.MaxValue),
                    killerId,
                    EnemiesRemaining == 0,
                    Math.Clamp(CurrentWave, 0, byte.MaxValue),
                    isBoss))
            {
                GD.PushError("[CombatManager] Combat presentation queue is full; kill feedback was dropped.");
            }

            if (enemyType == _currentWaveBossId && !string.IsNullOrEmpty(_currentWaveBossId))
                RecordLeaderReward(enemyType);
        }

        public void HandlePlayerDied()
        {
            if (_missionResultHandled ||
                _globalManager?.CurrentState != GameState.Combat ||
                CurrentPhase == CombatPhase.MissionFailed)
            {
                return;
            }

            SetPhase(CombatPhase.MissionFailed);
            EmitSignal(SignalName.CombatComplete, false);
            FinishMission(false);
        }

        private async void FinishMission(bool success)
        {
            if (_missionResultHandled)
                return;
            _missionResultHandled = true;

            CampaignManager campaign = CampaignManager.Instance;
            bool hadCampaignFlow = campaign.HasActiveNodeFlow;
            int score = Math.Max(0, GlobalManager.Instance.PlayerScore - _missionStartingScore);
            campaign.CompleteTacticalMission(success, score, 0, CurrentWave);
            if (success)
            {
                string missionId = $"mission_{GlobalManager.Instance.CurrentMissionIndex}";
                await LootRewardManager.Instance.OnCampaignMissionCompleted(missionId, 500);
            }

            var mission = JSONSyncManager.Instance?.GetMission(GlobalManager.Instance.CurrentMissionIndex);
            if (success && !hadCampaignFlow && mission != null && mission.HasVehicleBonus)
            {
                GD.Print($"[CombatManager] Vehicle bonus unlocked: {mission.VehicleType}");
                GlobalManager.Instance.StartVehicleBonus();
                SceneTransitionManager.Instance.TransitionToVehicleBonus();
            }
            else
            {
                if (success)
                    GlobalManager.Instance.MissionCompleted(GlobalManager.Instance.CurrentMissionIndex);
                else
                {
                    GlobalManager.Instance.SetMode(Sinerys.Vision.Core.GameMode.FFTCampaign);
                    GlobalManager.Instance.SetState(GameState.CampaignMap);
                }
                SceneTransitionManager.Instance.TransitionToNpcDialogue();
            }
        }

        private void CleanupCombat()
        {
            StopCampaignBossPreload();
            ClearActiveEnemies();
            _lootAndScoringSystem = null;
            _waves.Clear();
            CurrentWave = 0;
            EnemiesRemaining = 0;
            EnemiesKilledThisWave = 0;
            _currentWaveBossId = string.Empty;
            _waveBossSpawned = false;
            _waveTimer = 0.0f;
            _spawnTimer = 0.0f;
            _pendingEnemyType = string.Empty;
            _spawnCircuitOpenReported = false;
            _nextCampaignSpawnOffset = 0;
            _missionStartingScore = 0;
            TotalWaves = 0;
            CurrentEncounterProfile = default;
            Orchestrator.Instance?.ClearEncounterLatches();
            SetPhase(CombatPhase.WaitingForPortal);
            _missionResultHandled = false;
        }

        public void BindEncounterScoring(HordeLootAndScoringSystem scoring)
        {
            ArgumentNullException.ThrowIfNull(scoring);
            if (!CurrentEncounterProfile.UsesSharedLootScoring)
                throw new InvalidOperationException("The current encounter profile does not use shared scoring.");
            if (_lootAndScoringSystem is not null && _lootAndScoringSystem != scoring)
                throw new InvalidOperationException("A different scoring system is already bound to this encounter.");
            _lootAndScoringSystem = scoring;
        }

        public void UnbindEncounterScoring(HordeLootAndScoringSystem scoring)
        {
            if (_lootAndScoringSystem == scoring)
                _lootAndScoringSystem = null;
        }

        private void ClearActiveEnemies()
        {
            foreach (EnemyController enemy in _activeEnemies)
            {
                if (!GodotObject.IsInstanceValid(enemy))
                    continue;
                enemy.Destroyed -= OnCampaignEnemyDestroyed;
                enemy.QueueFree();
            }
            _activeEnemies.Clear();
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
    }
}
