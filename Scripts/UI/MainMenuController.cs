using Godot;
using Convergence.UI;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;

namespace Sinerys.Vision.UI
{
    public partial class MainMenuController : Control
    {
        private Button _createPilotButton = null!;
        private Button _campaignButton = null!;
        private Button _hordeButton = null!;
        private Button _pvpveButton = null!;
        private Button _hubButton = null!;
        private Button _exitButton = null!;

        public override void _Ready()
        {
            _createPilotButton = GetNode<Button>("CreatePilotButton");
            _campaignButton = GetNode<Button>("CampaignButton");
            _hordeButton = GetNode<Button>("HordeButton");
            _pvpveButton = GetNode<Button>("PvPvEButton");
            _hubButton = GetNode<Button>("ShelterButton");
            _exitButton = GetNode<Button>("ExitButton");
            _createPilotButton.Pressed += OnCreatePilotPressed;
            _campaignButton.Pressed += OnCampaignPressed;
            _hordeButton.Pressed += OnHordePressed;
            _pvpveButton.Pressed += OnPvPvEPressed;
            _hubButton.Pressed += OnHubPressed;
            _exitButton.Pressed += OnExitPressed;
            UiNavigation.Configure(
                this,
                new[] { _createPilotButton, _campaignButton, _hordeButton, _pvpveButton, _hubButton, _exitButton },
                _createPilotButton);
        }

        private void OnCreatePilotPressed()
        {
            Error error = GetTree().ChangeSceneToFile("res://Scenes/UI/CharacterCreator.tscn");
            if (error != Error.Ok)
                GD.PushError($"[MainMenu] Could not open the character creator: {error}.");
        }

        private void OnCampaignPressed()
        {
            Launch(GameModeLaunch.Campaign);
        }

        private void OnHordePressed()
        {
            Launch(GameModeLaunch.Horde);
        }

        private void OnPvPvEPressed()
        {
            Launch(GameModeLaunch.PvPvE);
        }

        private void OnExitPressed()
        {
            GetTree().Quit();
        }

        private void OnHubPressed()
        {
            Launch(GameModeLaunch.Shelter);
        }

        private void Launch(GameModeLaunch mode)
        {
            var payload = new GameModeLaunchPayload
            {
                Mode = mode
            };
            payload.Validate();
            GlobalManager.Instance.LaunchFromJson(GamePayloadJson.Serialize(payload));
        }
    }
}
