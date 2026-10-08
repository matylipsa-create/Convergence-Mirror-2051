using Godot;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Core;

namespace Sinerys.Vision.UI
{
    public partial class MainMenuController : Control
    {
        private Button _campaignButton = null!;
        private Button _hordeButton = null!;
        private Button _pvpveButton = null!;
        private Button _shelterButton = null!;
        private Button _exitButton = null!;
        private OptionButton _difficultyOption = null!;

        public override void _Ready()
        {
            _campaignButton = GetNode<Button>("CampaignButton");
            _hordeButton = GetNode<Button>("HordeButton");
            _pvpveButton = GetNode<Button>("PvPvEButton");
            _shelterButton = GetNode<Button>("ShelterButton");
            _exitButton = GetNode<Button>("ExitButton");
            _difficultyOption = GetNode<OptionButton>("DifficultyOption");
            _campaignButton.Pressed += OnCampaignPressed;
            _hordeButton.Pressed += OnHordePressed;
            _pvpveButton.Pressed += OnPvPvEPressed;
            _shelterButton.Pressed += OnShelterPressed;
            _exitButton.Pressed += OnExitPressed;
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

        private void OnShelterPressed()
        {
            Launch(GameModeLaunch.Shelter);
        }

        private void Launch(GameModeLaunch mode)
        {
            var payload = new GameModeLaunchPayload
            {
                Mode = mode,
                Difficulty = mode == GameModeLaunch.Campaign ? _difficultyOption.Selected + 1 : 1
            };
            payload.Validate();
            GlobalManager.Instance.LaunchFromJson(GamePayloadJson.Serialize(payload));
        }
    }
}
