using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using Convergence.Core;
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

        private List<WaveData> _waves = new();
        private float _waveTimer = 0f;
        private float _spawnTimer = 0f;
        private List<EnemyEntity> _activeEnemies = new();
        private readonly CircuitBreaker _spawnCircuitBreaker = new("combat-enemy-spawn");
        private Action? _spawnPendingEnemyAction;
        private SceneTree? _bossPreloadTree;
        private string _pendingEnemyType = string.Empty;
        private string _campaignBossPreloadId = string.Empty;
        private int _bossPreloadStage;
        private bool _campaignBossPreloadPending;
        private bool _spawnCircuitOpenReported;
        private int _missionStartingScore;
        private bool _missionResultHandled;
        private string _currentWaveBossId = string.Empty;
        private bool _waveBossSpawned;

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
            if (_globalManager.CurrentState == GameState.Combat)
                InitializeCombat(_globalManager.CurrentMissionIndex);
            GD.Print("[CombatManager] Ready — Serious Sam-style portal combat system.");
        }

        public override void _ExitTree()
        {
            StopCampaignBossPreload();
            if (_globalManager is not null && GodotObject.IsInstanceValid(_globalManager))
                _globalManager.StateChanged -= OnStateChanged;
            _enemyFactory.Dispose();
            if (_instance == this)
                _instance = null;
        }

        private void OnStateChanged(GameState newState, GameState oldState)
        {
            if (newState == GameState.Combat)
                InitializeCombat(GlobalManager.Instance.CurrentMissionIndex);
            else if (oldState == GameState.Combat && newState != GameState.Paused)
                CleanupCombat();
        }

        public void InitializeCombat(int missionIndex)
        {
            StopCampaignBossPreload();
            var mission = JSONSyncManager.Instance?.GetMission(missionIndex);
            if (mission == null) return;
            if (!string.IsNullOrEmpty(mission.BossId) &&
                mission.BossId.StartsWith("boss_", StringComparison.OrdinalIgnoreCase))
                StartCampaignBossPreload(mission.BossId);

            TotalWaves = mission.WaveCount;
            int difficulty = GlobalManager.Instance.CampaignDifficulty;
            CurrentWave = 0;
            _activeEnemies.Clear();
            _waves.Clear();
            _missionStartingScore = GlobalManager.Instance.PlayerScore;
            _missionResultHandled = false;

            for (int i = 0; i < TotalWaves; i++)
            {
                _waves.Add(new WaveData
                {
                    WaveNumber = i + 1,
                    EnemyTypes = mission.EnemyTypes,
                    EnemyCount = (5 + i * 3) * difficulty,
                    SpawnInterval = Mathf.Max(0.2f, (1.5f - i * 0.2f) / Mathf.Sqrt(difficulty)),
                    BossId = (i == TotalWaves - 1 && !string.IsNullOrEmpty(mission.BossId))
                        ? mission.BossId
                        : i % 3 == 2 ? "elite_enforcer" : ""
                });
            }

            SetPhase(CombatPhase.PortalOpening);
            GD.Print($"[CombatManager] Mission {missionIndex + 1} initialized — {TotalWaves} waves.");
        }

        private void StartCampaignBossPreload(string bossId)
        {
            _campaignBossPreloadId = bossId;
            _campaignBossPreloadPending = true;
            _bossPreloadStage = 0;
            SceneTree tree = GetTree();
            _bossPreloadTree = tree;
            tree.ProcessFrame += AdvanceCampaignBossPreload;
        }

        private void AdvanceCampaignBossPreload()
        {
            SceneTree? tree = _bossPreloadTree;
            if (tree is null)
                return;

            tree.ProcessFrame -= AdvanceCampaignBossPreload;
            if (!IsInsideTree())
            {
                StopCampaignBossPreload();
                return;
            }

            switch (_bossPreloadStage)
            {
                case 0:
                    _enemyFactory.LoadEnemyCatalog();
                    _bossPreloadStage = 1;
                    break;
                case 1:
                    _enemyFactory.LoadBossCatalog();
                    _bossPreloadStage = 2;
                    break;
                case 2:
                    if (_enemyFactory.TryPreload(_campaignBossPreloadId))
                    {
                        _campaignBossPreloadPending = false;
                        _bossPreloadTree = null;
                        return;
                    }
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Unsupported campaign boss preload stage '{_bossPreloadStage}'.");
            }

            tree.ProcessFrame += AdvanceCampaignBossPreload;
        }

        private void StopCampaignBossPreload()
        {
            if (_bossPreloadTree is not null)
            {
                _bossPreloadTree.ProcessFrame -= AdvanceCampaignBossPreload;
                _bossPreloadTree = null;
            }
            _campaignBossPreloadPending = false;
            _campaignBossPreloadId = string.Empty;
            _bossPreloadStage = 0;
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
            if (globalManager.CurrentState != GameState.Combat) return;

            switch (CurrentPhase)
            {
                case CombatPhase.PortalOpening:
                    if (_campaignBossPreloadPending)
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
                        var wave = _waves[CurrentWave - 1];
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
            if (enemyType.StartsWith("boss_", StringComparison.OrdinalIgnoreCase))
                SpawnCampaignBoss(enemyType);

            var enemy = new EnemyEntity(enemyType);
            _activeEnemies.Add(enemy);
            EnemiesRemaining = GetCurrentWaveTarget() - EnemiesKilledThisWave;
            GD.Print($"[CombatManager] Spawned {enemyType} — active: {_activeEnemies.Count}");
        }

        private void SpawnPendingEnemy() => SpawnEnemy(_pendingEnemyType);

        private void SpawnCampaignBoss(string bossId)
        {
            Node sceneRoot = GetTree().CurrentScene
                ?? throw new InvalidOperationException("A campaign boss requires an active mission scene.");
            ConquerOfDarkness.EnemyController boss = _enemyFactory.Create(bossId)
                ?? throw new InvalidOperationException(
                    $"Campaign boss profile '{bossId}' could not be instantiated.");

            boss.Destroyed += () => KillEnemy(bossId);
            sceneRoot.AddChild(boss);

            Vector3 spawnPosition = new(0.0f, 0.0f, -12.0f);
            if (GetTree().GetFirstNodeInGroup("Player") is Node3D player)
                spawnPosition = player.GlobalPosition - player.GlobalBasis.Z * 12.0f;
            boss.GlobalPosition = spawnPosition;
            GD.Print($"[CombatManager] Instantiated campaign boss profile '{bossId}'.");
        }

        public void KillEnemy(string enemyType)
        {
            int index = _activeEnemies.FindIndex(e => e.EnemyType == enemyType);
            if (index >= 0)
                _activeEnemies.RemoveAt(index);
            EnemiesKilledThisWave++;
            EnemiesRemaining = GetCurrentWaveTarget() - EnemiesKilledThisWave;
            EmitSignal(SignalName.EnemyKilled, enemyType);
            GlobalManager.Instance.PlayerScore += 100;
            if (enemyType == _currentWaveBossId && !string.IsNullOrEmpty(_currentWaveBossId))
                RecordLeaderReward(enemyType);

            if (GlobalManager.Instance.PlayerHealth <= 0 && CurrentPhase != CombatPhase.MissionFailed)
            {
                SetPhase(CombatPhase.MissionFailed);
                EmitSignal(SignalName.CombatComplete, false);
                FinishMission(false);
            }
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
                    GlobalManager.Instance.SetMode(GameMode.FFTCampaign);
                    GlobalManager.Instance.SetState(GameState.CampaignMap);
                }
                SceneTransitionManager.Instance.TransitionToNpcDialogue();
            }
        }

        private void CleanupCombat()
        {
            StopCampaignBossPreload();
            _activeEnemies.Clear();
            _waves.Clear();
            CurrentWave = 0;
            EnemiesRemaining = 0;
            EnemiesKilledThisWave = 0;
            SetPhase(CombatPhase.WaitingForPortal);
            _missionResultHandled = false;
        }
    }
}
