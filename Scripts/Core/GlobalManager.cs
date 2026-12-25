using Godot;
using System;
using System.Text.Json;
using Sinerys.Vision.Combat;
using Sinerys.Vision.Core.Payloads;
using Orchestrator = ConquerOfDarkness.Orchestrator;

namespace Sinerys.Vision.Core
{
    public enum GameState
    {
        Boot,
        MainMenu,
        CampaignMap,
        Combat,
        VehicleBonus,
        SSAlluvion,
        Horde,
        PvPvE,
        Paused,
        GameOver
    }

    public enum GameMode
    {
        FFTCampaign,
        PortalCombat,
        VehicleBonusStage,
        InterdimensionalRun,
        HordeSurvival,
        PvPvE,
        Transition
    }

    public partial class GlobalManager : Node
    {
        private enum GalleryTransitionState : byte
        {
            None,
            Opening,
            Active,
            Returning,
            ReturnFailedBeforeSwap,
            ReturnFailedAfterSwap,
            ReturnConfirmed
        }

        private static GlobalManager? _instance;
        private const int BasePlayerMaxHealth = 100;
        private const int CoopScalingPlayerCap = 4;
        private const string ShootingGalleryScenePath = "res://Scenes/Modes/ShootingGallery.tscn";
        private const string SSAlluvionScenePath = "res://Scenes/World/SSAlluvion.tscn";
        private const string MainMenuScenePath = "res://Scenes/World/Main.tscn";
        private int _appliedGlobalVitalityRank;
        private string? _galleryReturnScenePath;
        private GalleryTransitionState _galleryTransitionState;
        private bool _galleryOpenTransitionPending;
        private bool _galleryReturnTransitionPending;
        public static GlobalManager Instance =>
            _instance ?? throw new System.InvalidOperationException("GlobalManager is not initialized.");

        [Signal] public delegate void StateChangedEventHandler(GameState newState, GameState oldState);
        [Signal] public delegate void ModeChangedEventHandler(GameMode newMode, GameMode oldMode);

        public GameState CurrentState { get; private set; } = GameState.Boot;
        public GameMode CurrentMode { get; private set; } = GameMode.FFTCampaign;

        public int CurrentMissionIndex { get; set; } = 0;
        public int TotalMissions { get; set; } = 30;
        public int PlayerScore { get; set; } = 0;
        public int PlayerHealth { get; set; } = 100;
        public int PlayerMaxHealth { get; set; } = 100;
        public int CampaignDifficulty { get; set; } = 1;
        public float WorldAggressionLevel =>
            Mathf.Clamp(Orchestrator.Instance?.Campaign?.EnemyAggression ?? 0.5f, 0.1f, 1.0f);
        public int PlayerCount => CalculatePlayerCount(Multiplayer.GetPeers().Length);
        public float CoopDamageMultiplier => CalculateCoopDamageMultiplier(PlayerCount);
        public string LastMissionResultJson { get; private set; } = string.Empty;
        public string HordeProgressJson { get; private set; } = GamePayloadJson.Serialize(new HordeProgressPayload());
        public string PermanentBossRewardsJson { get; private set; } =
            GamePayloadJson.Serialize(new PermanentBossRewardLedgerPayload());

        [Signal]
        public delegate void MissionResultRecordedEventHandler(string payloadJson);

        [Signal]
        public delegate void HordeProgressUpdatedEventHandler(string payloadJson);

        public override void _Ready()
        {
            _instance = this;
            LoadHordeProgress();
            LoadPermanentBossRewards();
            RefreshPermanentPlayerHealth();
            GD.Print($"[GlobalManager] Sinerys Game Motor initialized — {TotalMissions} missions loaded.");
            SetState(GameState.MainMenu);
        }

        public void LaunchFromJson(string payloadJson)
        {
            GameModeLaunchPayload payload = GamePayloadJson.Deserialize<GameModeLaunchPayload>(payloadJson);
            payload.Validate();
            CampaignDifficulty = payload.Difficulty;

            switch (payload.Mode)
            {
                case GameModeLaunch.Campaign:
                    SetMode(GameMode.FFTCampaign);
                    SetState(GameState.CampaignMap);
                    SceneTransitionManager.Instance.TransitionToCampaignMap();
                    break;
                case GameModeLaunch.Horde:
                    SetMode(GameMode.HordeSurvival);
                    SetState(GameState.Horde);
                    SceneTransitionManager.Instance.TransitionToHorde();
                    break;
                case GameModeLaunch.PvPvE:
                    SetMode(GameMode.PvPvE);
                    SetState(GameState.PvPvE);
                    SceneTransitionManager.Instance.TransitionToPvPvE();
                    break;
                case GameModeLaunch.SSAlluvion:
                    OpenSSAlluvion();
                    SceneTransitionManager.Instance.TransitionToSSAlluvion();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(payload.Mode));
            }
        }

        public void RecordMissionResultJson(string payloadJson)
        {
            MissionResultPayload payload = GamePayloadJson.Deserialize<MissionResultPayload>(payloadJson);
            payload.Validate();
            LastMissionResultJson = GamePayloadJson.Serialize(payload);
            EmitSignal(SignalName.MissionResultRecorded, LastMissionResultJson);
            Orchestrator.Instance?.PublishMissionResultJson(LastMissionResultJson);
        }

        public void RecordHordeProgressJson(string payloadJson)
        {
            HordeProgressPayload incoming = GamePayloadJson.Deserialize<HordeProgressPayload>(payloadJson);
            incoming.Validate();
            HordeProgressPayload current = GamePayloadJson.Deserialize<HordeProgressPayload>(HordeProgressJson);
            if (incoming.HighestWave < current.HighestWave ||
                current.DefeatedBossMilestones.Exists(wave => !incoming.DefeatedBossMilestones.Contains(wave)) ||
                current.DefeatedLeaderWaves.Exists(wave => !incoming.DefeatedLeaderWaves.Contains(wave)) ||
                current.PermanentRewards.Exists(reward => !incoming.PermanentRewards.Contains(reward)))
            {
                throw new InvalidOperationException("Horde progress cannot move backwards.");
            }

            HordeProgressJson = GamePayloadJson.Serialize(incoming);
            SaveHordeProgress();
            EmitSignal(SignalName.HordeProgressUpdated, HordeProgressJson);
        }

        public void RecordPermanentBossRewardJson(string payloadJson)
        {
            PermanentBossRewardPayload reward = GamePayloadJson.Deserialize<PermanentBossRewardPayload>(payloadJson);
            reward.Validate();
            PermanentBossRewardLedgerPayload ledger =
                GamePayloadJson.Deserialize<PermanentBossRewardLedgerPayload>(PermanentBossRewardsJson);
            PermanentBossRewardPayload? existing = ledger.Rewards.Find(item => item.RewardId == reward.RewardId);
            if (existing is not null)
            {
                if (existing.BossId != reward.BossId || existing.Mode != reward.Mode)
                    throw new InvalidOperationException("Permanent reward identifier conflicts with saved data.");
                return;
            }

            ledger.Rewards.Add(reward);
            ledger.Validate();
            PermanentBossRewardsJson = GamePayloadJson.Serialize(ledger);
            SavePermanentBossRewards();
            if (!string.IsNullOrEmpty(reward.PassiveUpgradeId))
                RefreshPermanentPlayerHealth();
            Orchestrator.Instance?.PublishPermanentBossRewardJson(GamePayloadJson.Serialize(reward));
        }

        private void RefreshPermanentPlayerHealth()
        {
            int vitalityRank = GetPermanentHordeUpgradeRank("vitality");
            int previousMaxHealth = PlayerMaxHealth;
            PlayerMaxHealth = BasePlayerMaxHealth + vitalityRank * 10;
            if (vitalityRank > _appliedGlobalVitalityRank)
                PlayerHealth = Math.Min(PlayerMaxHealth, PlayerHealth + PlayerMaxHealth - previousMaxHealth);
            else
                PlayerHealth = Math.Min(PlayerHealth, PlayerMaxHealth);
            _appliedGlobalVitalityRank = vitalityRank;
        }

        public PermanentBossRewardPayload? GetPendingHordeUpgradeReward()
        {
            PermanentBossRewardLedgerPayload ledger =
                GamePayloadJson.Deserialize<PermanentBossRewardLedgerPayload>(PermanentBossRewardsJson);
            ledger.Validate();
            return ledger.Rewards.Find(reward =>
                reward.Mode == "horde" &&
                reward.HighestWave > 0 &&
                reward.HighestWave % 100 == 0 &&
                string.IsNullOrEmpty(reward.PassiveUpgradeId));
        }

        public int GetPermanentHordeUpgradeRank(string upgradeId)
        {
            return GetPermanentUpgradeRank(upgradeId);
        }

        public int GetPermanentUpgradeRank(string upgradeId)
        {
            if (upgradeId is not ("vitality" or "weapon_calibration" or "field_training"))
                throw new ArgumentException("Unknown permanent Horde upgrade.", nameof(upgradeId));

            PermanentBossRewardLedgerPayload ledger =
                GamePayloadJson.Deserialize<PermanentBossRewardLedgerPayload>(PermanentBossRewardsJson);
            ledger.Validate();
            int rank = 0;
            foreach (PermanentBossRewardPayload reward in ledger.Rewards)
            {
                if (reward.PassiveUpgradeId == upgradeId)
                    rank++;
            }
            return Math.Min(10, rank);
        }

        public float GetPermanentDamageMultiplier() =>
            1.0f + GetPermanentUpgradeRank("weapon_calibration") * 0.05f;

        public float GetPermanentMoveSpeedMultiplier() =>
            1.0f + GetPermanentUpgradeRank("field_training") * 0.03f;

        public void ApplyPermanentHordeUpgrade(string rewardId, string upgradeId)
        {
            if (string.IsNullOrWhiteSpace(rewardId))
                throw new ArgumentException("A Horde reward identifier is required.", nameof(rewardId));
            if (upgradeId is not ("vitality" or "weapon_calibration" or "field_training"))
                throw new ArgumentException("Unknown permanent Horde upgrade.", nameof(upgradeId));

            PermanentBossRewardLedgerPayload ledger =
                GamePayloadJson.Deserialize<PermanentBossRewardLedgerPayload>(PermanentBossRewardsJson);
            ledger.Validate();
            PermanentBossRewardPayload reward = ledger.Rewards.Find(item => item.RewardId == rewardId)
                ?? throw new InvalidOperationException($"Horde reward '{rewardId}' is not recorded.");
            if (reward.Mode != "horde" || reward.HighestWave <= 0 || reward.HighestWave % 100 != 0)
                throw new InvalidOperationException($"Reward '{rewardId}' cannot unlock a Horde upgrade.");
            if (reward.PassiveUpgradeId == upgradeId)
                return;
            if (!string.IsNullOrEmpty(reward.PassiveUpgradeId))
                throw new InvalidOperationException($"Reward '{rewardId}' has already been spent.");
            if (GetPermanentUpgradeRank(upgradeId) >= 10)
                throw new InvalidOperationException($"Permanent upgrade '{upgradeId}' has reached its rank limit.");

            reward.PassiveUpgradeId = upgradeId;
            reward.Validate();
            ledger.Validate();
            PermanentBossRewardsJson = GamePayloadJson.Serialize(ledger);
            SavePermanentBossRewards();
            RefreshPermanentPlayerHealth();
            Orchestrator.Instance?.PublishPermanentBossRewardJson(GamePayloadJson.Serialize(reward));
        }

        public void SetState(GameState newState)
        {
            if (newState == CurrentState) return;
            var old = CurrentState;
            CurrentState = newState;
            EmitSignal(SignalName.StateChanged, (int)newState, (int)old);
            GD.Print($"[GlobalManager] State: {old} → {newState}");

            if (newState == GameState.Paused)
                GetTree().Paused = true;
            else if (old == GameState.Paused)
                GetTree().Paused = false;

            if (newState == GameState.GameOver)
            {
                SceneTransitionManager.Instance.TransitionToMainMenu();
            }
        }

        public void SetMode(GameMode newMode)
        {
            if (newMode == CurrentMode) return;
            var old = CurrentMode;
            CurrentMode = newMode;
            EmitSignal(SignalName.ModeChanged, (int)newMode, (int)old);
            GD.Print($"[GlobalManager] Mode: {old} → {newMode}");
        }

        public void StartCampaign()
        {
            CurrentMissionIndex = 0;
            SetMode(GameMode.FFTCampaign);
            SetState(GameState.CampaignMap);
        }

        public void StartMission(int index)
        {
            bool restartingActiveCombat = CurrentState == GameState.Combat;
            CurrentMissionIndex = index;
            SetMode(GameMode.PortalCombat);
            PlayerHealth = PlayerMaxHealth;
            SetState(GameState.Combat);
            if (restartingActiveCombat)
                CombatManager.Instance.InitializeCombat(index);
        }

        public void StartVehicleBonus()
        {
            SetMode(GameMode.VehicleBonusStage);
            SetState(GameState.VehicleBonus);
        }

        public void StartInterdimensionalRun()
        {
            SetMode(GameMode.InterdimensionalRun);
            SetState(GameState.VehicleBonus);
        }

        public void OpenSSAlluvion()
        {
            SetMode(GameMode.FFTCampaign);
            SetState(GameState.SSAlluvion);
        }

        public void MissionCompleted(int index)
        {
            GD.Print($"[GlobalManager] Mission {index + 1}/{TotalMissions} completed.");
            if (index + 1 >= TotalMissions)
            {
                SetState(GameState.GameOver);
                return;
            }
            SetMode(GameMode.FFTCampaign);
            SetState(GameState.CampaignMap);
        }

        public override void _Input(InputEvent @event)
        {
            ConquerOfDarkness.UserSettingsManager? settings =
                GetTree().Root.GetNodeOrNull<ConquerOfDarkness.UserSettingsManager>("UserSettingsManager");
            if (settings?.IsCapturingKeyBinding == true)
                return;

            if (@event is InputEventKey { Pressed: true, Echo: false } &&
                @event.IsActionPressed("open_gallery"))
            {
                ToggleShootingGallery();
                GetViewport().SetInputAsHandled();
                return;
            }

            if (@event.IsActionPressed("pause") && CurrentState == GameState.Combat)
                SetState(GameState.Paused);
            else if (@event.IsActionPressed("pause") && CurrentState == GameState.Paused)
                SetState(GameState.Combat);
        }

        public static int CalculatePlayerCount(int connectedPeerCount)
        {
            if (connectedPeerCount < 0)
                throw new ArgumentOutOfRangeException(nameof(connectedPeerCount));
            return connectedPeerCount + 1;
        }

        public static float CalculateCoopDamageMultiplier(int playerCount)
        {
            if (playerCount < 1)
                throw new ArgumentOutOfRangeException(nameof(playerCount));
            return 1.0f + (Math.Min(playerCount, CoopScalingPlayerCap) - 1) * 0.5f;
        }

        public float GetAggressionForEnemy(string enemyId)
        {
            if (string.IsNullOrWhiteSpace(enemyId))
                throw new ArgumentException("Enemy ID cannot be empty.", nameof(enemyId));
            return WorldAggressionLevel;
        }

        public bool ShouldUseAoE() => PlayerCount >= 3 || WorldAggressionLevel > 0.7f;

        private void ToggleShootingGallery()
        {
            if (_galleryOpenTransitionPending || _galleryReturnTransitionPending)
                return;

            string currentScenePath = GetTree().CurrentScene?.SceneFilePath ?? string.Empty;
            bool retryReturn = _galleryTransitionState is
                GalleryTransitionState.ReturnFailedBeforeSwap or
                GalleryTransitionState.ReturnFailedAfterSwap;
            if (currentScenePath == ShootingGalleryScenePath || retryReturn)
            {
                string returnPath = _galleryReturnScenePath ?? MainMenuScenePath;
                GD.Print($"[GlobalManager] Returning from shooting gallery to {returnPath}.");
                SceneTransitionManager transitionManager = SceneTransitionManager.Instance;
                _galleryReturnTransitionPending = true;
                _galleryTransitionState = GalleryTransitionState.Returning;
                transitionManager.TransitionFinished += OnGalleryReturnTransitionFinished;
                if (!transitionManager.TryTransitionTo(returnPath))
                {
                    transitionManager.TransitionFinished -= OnGalleryReturnTransitionFinished;
                    _galleryReturnTransitionPending = false;
                    _galleryTransitionState = GalleryTransitionState.ReturnFailedBeforeSwap;
                }
                return;
            }

            _galleryReturnScenePath = string.IsNullOrWhiteSpace(currentScenePath)
                ? MainMenuScenePath
                : currentScenePath;
            _galleryTransitionState = GalleryTransitionState.Opening;
            GD.Print("[GlobalManager] Opening shooting gallery.");
            SceneTransitionManager transitionToGallery = SceneTransitionManager.Instance;
            _galleryOpenTransitionPending = true;
            transitionToGallery.TransitionFinished += OnGalleryOpenTransitionFinished;
            if (!transitionToGallery.TryTransitionTo(ShootingGalleryScenePath))
            {
                transitionToGallery.TransitionFinished -= OnGalleryOpenTransitionFinished;
                _galleryOpenTransitionPending = false;
                _galleryReturnScenePath = null;
                _galleryTransitionState = GalleryTransitionState.None;
            }
        }

        public void OpenShootingGallery() => ToggleShootingGallery();

        private void OnGalleryOpenTransitionFinished(SceneTransitionResult result)
        {
            SceneTransitionManager.Instance.TransitionFinished -= OnGalleryOpenTransitionFinished;
            _galleryOpenTransitionPending = false;
            if (!string.Equals(result.TargetPath, ShootingGalleryScenePath, StringComparison.Ordinal))
            {
                _galleryReturnScenePath = null;
                _galleryTransitionState = GalleryTransitionState.None;
                return;
            }

            string activeScenePath = GetTree().CurrentScene?.SceneFilePath ?? string.Empty;
            if (result.SceneSwapConfirmed &&
                string.Equals(activeScenePath, ShootingGalleryScenePath, StringComparison.Ordinal))
            {
                _galleryTransitionState = GalleryTransitionState.Active;
                return;
            }

            if (result.SceneSwapOccurred ||
                result.Phase == SceneTransitionPhase.FailedAfterSwap)
            {
                _galleryTransitionState = GalleryTransitionState.ReturnFailedAfterSwap;
                GD.PushWarning(
                    "[GlobalManager] Gallery opening changed scenes without confirming the gallery; " +
                    "preserving the return route for recovery.");
                return;
            }

            _galleryReturnScenePath = null;
            _galleryTransitionState = GalleryTransitionState.None;
            if (!result.Succeeded)
            {
                GD.PushWarning(
                    "[GlobalManager] Shooting gallery did not become the active scene; cleared the unused return route.");
            }
        }

        private void OnGalleryReturnTransitionFinished(SceneTransitionResult result)
        {
            SceneTransitionManager.Instance.TransitionFinished -= OnGalleryReturnTransitionFinished;
            _galleryReturnTransitionPending = false;

            string returnPath = _galleryReturnScenePath ?? MainMenuScenePath;
            if (!string.Equals(result.TargetPath, returnPath, StringComparison.Ordinal))
            {
                _galleryTransitionState = result.SceneSwapOccurred
                    ? GalleryTransitionState.ReturnFailedAfterSwap
                    : GalleryTransitionState.ReturnFailedBeforeSwap;
                return;
            }

            string activeScenePath = GetTree().CurrentScene?.SceneFilePath ?? string.Empty;
            if (result.SceneSwapConfirmed &&
                string.Equals(activeScenePath, returnPath, StringComparison.Ordinal))
            {
                _galleryReturnScenePath = null;
                _galleryTransitionState = GalleryTransitionState.ReturnConfirmed;
                if (string.Equals(returnPath, SSAlluvionScenePath, StringComparison.Ordinal))
                    OpenSSAlluvion();
                return;
            }

            _galleryTransitionState = result.SceneSwapOccurred ||
                result.Phase == SceneTransitionPhase.FailedAfterSwap
                ? GalleryTransitionState.ReturnFailedAfterSwap
                : GalleryTransitionState.ReturnFailedBeforeSwap;
            GD.PushWarning(
                $"[GlobalManager] Gallery return to '{returnPath}' was not confirmed " +
                $"(phase: {result.Phase}, transition success: {result.Succeeded}); " +
                "keeping the route for retry.");
        }

        private void LoadHordeProgress()
        {
            const string path = "user://horde_progress.json";
            if (!Godot.FileAccess.FileExists(path))
                return;

            using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read)
                ?? throw new InvalidOperationException("Could not open saved horde progression.");
            HordeProgressPayload payload = GamePayloadJson.Deserialize<HordeProgressPayload>(file.GetAsText());
            payload.Validate();
            HordeProgressJson = GamePayloadJson.Serialize(payload);
        }

        private void SaveHordeProgress()
        {
            const string path = "user://horde_progress.json";
            using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write)
                ?? throw new InvalidOperationException($"Could not save horde progression: {Godot.FileAccess.GetOpenError()}.");
            file.StoreString(HordeProgressJson);
        }

        private void LoadPermanentBossRewards()
        {
            const string path = "user://permanent_boss_rewards.json";
            if (!Godot.FileAccess.FileExists(path))
                return;

            using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read)
                ?? throw new InvalidOperationException("Could not open permanent boss rewards.");
            PermanentBossRewardLedgerPayload ledger =
                GamePayloadJson.Deserialize<PermanentBossRewardLedgerPayload>(file.GetAsText());
            ledger.Validate();
            PermanentBossRewardsJson = GamePayloadJson.Serialize(ledger);
        }

        private void SavePermanentBossRewards()
        {
            const string path = "user://permanent_boss_rewards.json";
            using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write)
                ?? throw new InvalidOperationException(
                    $"Could not save permanent boss rewards: {Godot.FileAccess.GetOpenError()}.");
            file.StoreString(PermanentBossRewardsJson);
        }
    }
}
