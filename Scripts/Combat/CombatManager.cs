using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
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
        public static CombatManager Instance =>
            _instance ?? throw new System.InvalidOperationException("CombatManager is not initialized.");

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
        private bool _spawnCircuitOpenReported;
        private int _missionStartingScore;
        private bool _missionResultHandled;
        private string _currentWaveBossId = string.Empty;
        private bool _waveBossSpawned;
        private GlobalManager? _globalManager;

        public static bool TryGetInstance(out CombatManager? manager)
        {
            if (_instance is not null && GodotObject.IsInstanceValid(_instance))
            {
                manager = _instance;
                return true;
            }

            manager = null;
            return false;
        }

        public override void _EnterTree()
        {
            if (_instance is not null &&
                GodotObject.IsInstanceValid(_instance) &&
                _instance != this)
            {
                throw new InvalidOperationException("Only one CombatManager may be active.");
            }

            _instance = this;
        }

        public override void _Ready()
        {
            _globalManager = GlobalManager.Instance;
            _globalManager.StateChanged += OnStateChanged;
            GD.Print("[CombatManager] Ready — Serious Sam-style portal combat system.");
        }

        public override void _ExitTree()
        {
            if (_globalManager is not null && GodotObject.IsInstanceValid(_globalManager))
                _globalManager.StateChanged -= OnStateChanged;

            CleanupCombat();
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
            var mission = JSONSyncManager.Instance?.GetMission(missionIndex);
            if (mission == null) return;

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

        public void SetPhase(CombatPhase phase)
        {
            CurrentPhase = phase;
            EmitSignal(SignalName.PhaseChanged, (int)phase);
            GD.Print($"[CombatManager] Phase → {phase}");
        }

        public override void _Process(double delta)
        {
            if (GlobalManager.Instance.CurrentState != GameState.Combat) return;

            switch (CurrentPhase)
            {
                case CombatPhase.PortalOpening:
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
                            if (_spawnCircuitBreaker.TryExecute(() => SpawnEnemy(enemyType), out Exception? failure))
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

        internal EnemyEntity SpawnEnemy(string enemyType)
        {
            if (string.IsNullOrWhiteSpace(enemyType))
                throw new ArgumentException("Enemy type cannot be empty.", nameof(enemyType));

            var enemy = new EnemyEntity(enemyType);
            try
            {
                AddChild(enemy);
                enemy.AddToGroup("Enemies");
                _activeEnemies.Add(enemy);
            }
            catch
            {
                if (GodotObject.IsInstanceValid(enemy) && !enemy.IsQueuedForDeletion())
                    enemy.QueueFree();
                throw;
            }

            EnemiesRemaining = GetCurrentWaveTarget() - EnemiesKilledThisWave;
            GD.Print($"[CombatManager] Spawned {enemyType} — active: {_activeEnemies.Count}");
            return enemy;
        }

        public void KillEnemy(string enemyType)
        {
            EnemyEntity? enemy = _activeEnemies.Find(e => e.EnemyType == enemyType);
            if (enemy is not null)
                KillEnemy(enemy);
        }

        public bool KillEnemy(EnemyEntity enemy)
        {
            ArgumentNullException.ThrowIfNull(enemy);
            int index = _activeEnemies.IndexOf(enemy);
            if (index < 0)
                return false;

            _activeEnemies.RemoveAt(index);
            if (GodotObject.IsInstanceValid(enemy) && !enemy.IsQueuedForDeletion())
                enemy.QueueFree();
            EnemiesKilledThisWave++;
            EnemiesRemaining = GetCurrentWaveTarget() - EnemiesKilledThisWave;
            EmitSignal(SignalName.EnemyKilled, enemy.EnemyType);
            GlobalManager.Instance.PlayerScore += 100;
            if (enemy.EnemyType == _currentWaveBossId && !string.IsNullOrEmpty(_currentWaveBossId))
                RecordLeaderReward(enemy.EnemyType);

            if (GlobalManager.Instance.PlayerHealth <= 0 && CurrentPhase != CombatPhase.MissionFailed)
            {
                SetPhase(CombatPhase.MissionFailed);
                EmitSignal(SignalName.CombatComplete, false);
                FinishMission(false);
            }

            return true;
        }

        private void FinishMission(bool success)
        {
            if (_missionResultHandled)
                return;
            _missionResultHandled = true;

            CampaignManager campaign = CampaignManager.Instance;
            bool hadCampaignFlow = campaign.HasActiveNodeFlow;
            int score = Math.Max(0, GlobalManager.Instance.PlayerScore - _missionStartingScore);
            campaign.CompleteTacticalMission(success, score, 0, CurrentWave);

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

        internal void CleanupCombat()
        {
            foreach (EnemyEntity enemy in _activeEnemies)
            {
                if (GodotObject.IsInstanceValid(enemy) && !enemy.IsQueuedForDeletion())
                    enemy.QueueFree();
            }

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
