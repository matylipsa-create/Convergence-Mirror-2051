using Godot;
using System;
using System.Threading.Tasks;

namespace Sinerys.Vision.Core
{
    public enum TransitionType
    {
        FadeToBlack,
        FadeToWhite,
        IrisWipe,
        PortalSwirl,
        VehicleLaunch,
        Instant
    }

    public partial class SceneTransitionManager : Node
    {
        private static SceneTransitionManager? _instance;
        public static SceneTransitionManager Instance =>
            _instance ?? throw new System.InvalidOperationException("SceneTransitionManager is not initialized.");

        public event Action<string, bool>? TransitionCompleted;

        private ColorRect? _overlay;
        private bool _transitioning = false;

        public override void _Ready()
        {
            _instance = this;
            _overlay = new ColorRect
            {
                Color = new Color(0, 0, 0, 0),
                MouseFilter = Control.MouseFilterEnum.Ignore
            };
            _overlay.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            AddChild(_overlay);

            var animPlayer = new AnimationPlayer();
            _overlay.AddChild(animPlayer);
            GD.Print("[SceneTransitionManager] Ready.");
        }

        public void TransitionTo(string scenePath, TransitionType type = TransitionType.FadeToBlack, float duration = 0.8f)
        {
            TryTransitionTo(scenePath, type, duration);
        }

        public bool TryTransitionTo(
            string scenePath,
            TransitionType type = TransitionType.FadeToBlack,
            float duration = 0.8f)
        {
            if (_overlay == null)
                throw new System.InvalidOperationException("Scene transition overlay is not initialized.");
            if (string.IsNullOrWhiteSpace(scenePath))
                throw new ArgumentException("Scene path cannot be empty.", nameof(scenePath));
            if (!float.IsFinite(duration) || duration < 0.0f)
                throw new ArgumentOutOfRangeException(nameof(duration));

            if (_transitioning)
                return false;
            _transitioning = true;
            GD.Print($"[SceneTransitionManager] Transition → {scenePath} ({type}, {duration}s)");
            _ = TransitionToAsync(scenePath, duration);
            return true;
        }

        private async Task TransitionToAsync(string scenePath, float duration)
        {
            ColorRect overlay = _overlay
                ?? throw new InvalidOperationException("Scene transition overlay is not initialized.");
            float halfDur = duration * 0.5f;
            bool succeeded = false;
            try
            {
                Error requestResult = ResourceLoader.LoadThreadedRequest(
                    scenePath,
                    "PackedScene",
                    useSubThreads: true);
                if (requestResult != Error.Ok && requestResult != Error.Busy)
                    throw new InvalidOperationException(
                        $"Could not start loading '{scenePath}': {requestResult}.");

                Tween fadeOut = CreateTween();
                fadeOut.TweenProperty(overlay, new NodePath("color:a"), 1.0f, halfDur);
                await ToSignal(fadeOut, Tween.SignalName.Finished);

                ResourceLoader.ThreadLoadStatus status;
                do
                {
                    status = ResourceLoader.LoadThreadedGetStatus(scenePath);
                    if (status == ResourceLoader.ThreadLoadStatus.InProgress)
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }
                while (status == ResourceLoader.ThreadLoadStatus.InProgress);

                if (status != ResourceLoader.ThreadLoadStatus.Loaded)
                    throw new InvalidOperationException(
                        $"Loading '{scenePath}' failed with status {status}.");

                PackedScene scene = ResourceLoader.LoadThreadedGet(scenePath) as PackedScene
                    ?? throw new InvalidOperationException(
                        $"Loaded scene '{scenePath}' is not a PackedScene.");
                Error changeResult = GetTree().ChangeSceneToPacked(scene);
                if (changeResult != Error.Ok)
                    throw new InvalidOperationException(
                        $"Could not activate '{scenePath}': {changeResult}.");

                Tween fadeIn = CreateTween();
                fadeIn.TweenProperty(overlay, new NodePath("color:a"), 0.0f, halfDur);
                await ToSignal(fadeIn, Tween.SignalName.Finished);
                succeeded = true;
            }
            catch (Exception exception)
            {
                overlay.Color = new Color(0, 0, 0, 0);
                GD.PushError($"[SceneTransitionManager] Transition to '{scenePath}' failed: {exception}");
            }
            finally
            {
                _transitioning = false;
                TransitionCompleted?.Invoke(scenePath, succeeded);
            }
        }

        public void TransitionToMission(int missionIndex, TransitionType type = TransitionType.PortalSwirl)
        {
            GD.Print($"[SceneTransitionManager] Entering mission {missionIndex + 1} via {type}");
            TransitionTo("res://Scenes/Levels/CombatLevel.tscn", type, 1.0f);
        }

        public void TransitionToCampaignMap(TransitionType type = TransitionType.IrisWipe)
        {
            TransitionTo("res://Scenes/Levels/CampaignMap.tscn", type, 0.6f);
        }

        public void TransitionToVehicleBonus(TransitionType type = TransitionType.VehicleLaunch)
        {
            TransitionTo("res://Scenes/Vehicles/BonusStage.tscn", type, 1.2f);
        }

        public void TransitionToInterdimensionalRun(TransitionType type = TransitionType.VehicleLaunch)
        {
            TransitionTo("res://Scenes/Vehicles/BonusStage.tscn", type, 1.2f);
        }

        public void TransitionToHorde(TransitionType type = TransitionType.IrisWipe)
        {
            TransitionTo("res://Scenes/Modes/Horde/HordeCamp.tscn", type, 0.8f);
        }

        public void TransitionToPvPvE(TransitionType type = TransitionType.PortalSwirl)
        {
            TransitionTo("res://Scenes/Modes/PvPvE/PvPvEArena.tscn", type, 1.0f);
        }

        public void TransitionToCampaignLandingZone(TransitionType type = TransitionType.VehicleLaunch)
        {
            TransitionTo("res://Scenes/Campaign/CampaignLandingZone.tscn", type, 0.7f);
        }

        public void TransitionToNpcDialogue(TransitionType type = TransitionType.IrisWipe)
        {
            TransitionTo("res://Scenes/Campaign/NpcDialogue.tscn", type, 0.6f);
        }

        public void TransitionToSSAlluvion(TransitionType type = TransitionType.IrisWipe)
        {
            TransitionTo("res://Scenes/World/SSAlluvion.tscn", type, 0.8f);
        }

        public void TransitionToMainMenu(TransitionType type = TransitionType.FadeToBlack)
        {
            TransitionTo("res://Scenes/World/Main.tscn", type, 0.5f);
        }
    }
}
