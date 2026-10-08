using Godot;
using System;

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
            if (_overlay == null)
                throw new System.InvalidOperationException("Scene transition overlay is not initialized.");

            ColorRect overlay = _overlay;
            if (_transitioning) return;
            _transitioning = true;
            GD.Print($"[SceneTransitionManager] Transition → {scenePath} ({type}, {duration}s)");

            var tween = CreateTween();
            tween.SetParallel(false);

            float halfDur = duration * 0.5f;

            tween.TweenMethod(Callable.From<float>((float alpha) =>
            {
                overlay.Color = new Color(0, 0, 0, alpha);
            }), 0.0f, 1.0f, halfDur);

            tween.TweenCallback(Callable.From(() =>
            {
                GetTree().ChangeSceneToFile(scenePath);
            }));

            tween.TweenMethod(Callable.From<float>((float alpha) =>
            {
                overlay.Color = new Color(0, 0, 0, alpha);
            }), 1.0f, 0.0f, halfDur);

            tween.TweenCallback(Callable.From(() =>
            {
                _transitioning = false;
            }));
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

        public void TransitionToShelterCamp(TransitionType type = TransitionType.IrisWipe)
        {
            TransitionTo("res://Scenes/World/ShelterCamp.tscn", type, 0.8f);
        }

        public void TransitionToMainMenu(TransitionType type = TransitionType.FadeToBlack)
        {
            TransitionTo("res://Scenes/UI/MainMenu.tscn", type, 0.5f);
        }
    }
}
