using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Convergence.Core;
using Convergence.UI;
using Sinerys.Core.Persistence;
using Sinerys.Vision.Campaign;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;

namespace Convergence.World
{
    public partial class SSAlluvionHubController : Node3D
    {
        private BountyManager? _bountyManager;
        private VBoxContainer? _bountyList;
        private Label? _bountyStatus;
        private CanvasLayer? _hubInterface;
        private ShopUI? _shopUi;
        private OptionButton? _missionSelector;
        private Button? _deployMissionButton;
        private CampaignManager? _campaignManager;
        private AegisHangarPanel? _hangarPanel;
        private readonly List<int> _missionNodeIds = new();

        public override void _Ready()
        {
            BuildHubInterface();
            _bountyManager = BountyManager.Instance;
            _campaignManager = CampaignManager.Instance;
            _bountyManager.BountyChanged += OnBountyChanged;
            RefreshBountyBoard();
            RefreshMissionSelector();
            UiNavigation.ConfigureAllButtons(GetNode<CanvasLayer>("HubInterface"));
            GD.Print("[SS Alluvion] Hub inicializado. Bienvenido a bordo, Portador.");
        }

        public override void _ExitTree()
        {
            if (_bountyManager is not null && GodotObject.IsInstanceValid(_bountyManager))
                _bountyManager.BountyChanged -= OnBountyChanged;
            if (_shopUi is not null && GodotObject.IsInstanceValid(_shopUi))
                _shopUi.Closed -= OnShopClosed;
            if (_hangarPanel is not null && GodotObject.IsInstanceValid(_hangarPanel))
                _hangarPanel.Closed -= OnHangarClosed;
        }

        private void BuildHubInterface()
        {
            var layer = new CanvasLayer { Name = "HubInterface" };
            _hubInterface = layer;
            AddChild(layer);

            var panel = new PanelContainer
            {
                Position = new Vector2(24.0f, 24.0f),
                CustomMinimumSize = new Vector2(430.0f, 0.0f)
            };
            layer.AddChild(panel);

            var layout = new VBoxContainer();
            layout.AddThemeConstantOverride("separation", 10);
            panel.AddChild(layout);

            layout.AddChild(new Label
            {
                Text = "SS ALLUVION  //  OPERATIONS",
                HorizontalAlignment = HorizontalAlignment.Center
            });

            var serviceButtons = new HBoxContainer();
            serviceButtons.AddThemeConstantOverride("separation", 8);
            layout.AddChild(serviceButtons);

            var simulatorButton = new Button
            {
                Text = "OPEN SHOOTING SIMULATOR",
                CustomMinimumSize = new Vector2(196.0f, 44.0f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            simulatorButton.Pressed += GlobalManager.Instance.OpenShootingGallery;
            serviceButtons.AddChild(simulatorButton);

            var shopButton = new Button
            {
                Text = "SHOP",
                CustomMinimumSize = new Vector2(196.0f, 44.0f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            shopButton.Pressed += OpenShop;
            serviceButtons.AddChild(shopButton);

            var hangarButton = new Button
            {
                Text = "HANGAR",
                CustomMinimumSize = new Vector2(0.0f, 44.0f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            hangarButton.Pressed += OpenHangar;
            layout.AddChild(hangarButton);

            var hordeButton = new Button
            {
                Text = "HORDA //  SUPERVIVENCIA",
                CustomMinimumSize = new Vector2(0.0f, 44.0f)
            };
            hordeButton.Pressed += OpenHorde;
            layout.AddChild(hordeButton);

            layout.AddChild(new Label
            {
                Text = "CAMPAIGN OPERATIONS",
                HorizontalAlignment = HorizontalAlignment.Center
            });
            _missionSelector = new OptionButton
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            _missionSelector.ItemSelected += OnMissionSelected;
            layout.AddChild(_missionSelector);

            _deployMissionButton = new Button
            {
                Text = "DEPLOY SELECTED MISSION",
                CustomMinimumSize = new Vector2(0.0f, 40.0f)
            };
            _deployMissionButton.Pressed += DeploySelectedMission;
            layout.AddChild(_deployMissionButton);

            var campaignActions = new HBoxContainer();
            campaignActions.AddThemeConstantOverride("separation", 8);
            layout.AddChild(campaignActions);
            var campaignMapButton = new Button
            {
                Text = "CAMPAIGN MAP",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            campaignMapButton.Pressed += ReturnToCampaignMap;
            campaignActions.AddChild(campaignMapButton);
            var mainMenuButton = new Button
            {
                Text = "MAIN MENU",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            mainMenuButton.Pressed += ExitToMainMenu;
            campaignActions.AddChild(mainMenuButton);

            layout.AddChild(new Label { Text = "DAILY CONTRACTS" });
            _bountyStatus = new Label { Text = "Loading contracts..." };
            layout.AddChild(_bountyStatus);
            _bountyList = new VBoxContainer();
            _bountyList.AddThemeConstantOverride("separation", 6);
            layout.AddChild(_bountyList);
        }

        private void RefreshMissionSelector()
        {
            if (_missionSelector is null || _deployMissionButton is null)
                return;

            _missionSelector.Clear();
            _missionNodeIds.Clear();
            CampaignManager campaign = _campaignManager
                ?? throw new InvalidOperationException("CampaignManager is unavailable.");
            foreach (CampaignNode node in campaign.GetUnlockedNodes().OrderBy(node => node.Id))
            {
                _missionSelector.AddItem($"{node.Id:00}  //  {node.Name}");
                _missionNodeIds.Add(node.Id);
            }

            bool hasAvailableMissions = _missionNodeIds.Count > 0;
            _deployMissionButton.Disabled = !hasAvailableMissions;
            if (hasAvailableMissions)
                _missionSelector.Select(0);
        }

        private void OnMissionSelected(long selectedIndex)
        {
            if (_deployMissionButton is not null)
                _deployMissionButton.Disabled =
                    selectedIndex < 0 || selectedIndex >= _missionNodeIds.Count;
        }

        private void DeploySelectedMission()
        {
            if (_missionSelector is null ||
                _missionSelector.Selected < 0 ||
                _missionSelector.Selected >= _missionNodeIds.Count)
            {
                GD.PushWarning("[SS Alluvion] No unlocked campaign mission is selected.");
                RefreshMissionSelector();
                return;
            }

            CampaignManager campaign = _campaignManager
                ?? throw new InvalidOperationException("CampaignManager is unavailable.");
            campaign.SelectNode(_missionNodeIds[_missionSelector.Selected]);
        }

        private void ReturnToCampaignMap()
        {
            GlobalManager.Instance.SetMode(GameMode.FFTCampaign);
            GlobalManager.Instance.SetState(GameState.CampaignMap);
            SceneTransitionManager.Instance.TransitionToCampaignMap();
        }

        private void OpenHorde()
        {
            var payload = new GameModeLaunchPayload { Mode = GameModeLaunch.Horde };
            GlobalManager.Instance.LaunchFromJson(GamePayloadJson.Serialize(payload));
        }

        private void OpenShop()
        {
            if (_shopUi is not null && GodotObject.IsInstanceValid(_shopUi))
                return;
            if (_hubInterface is null)
                throw new InvalidOperationException("Hub interface is unavailable.");

            _shopUi = new ShopUI { Name = "ShopUI" };
            _shopUi.Closed += OnShopClosed;
            _hubInterface.AddChild(_shopUi);
        }

        private void OnShopClosed()
        {
            if (_shopUi is not null && GodotObject.IsInstanceValid(_shopUi))
                _shopUi.Closed -= OnShopClosed;
            _shopUi = null;
            if (_hubInterface is not null && GodotObject.IsInstanceValid(_hubInterface))
                UiNavigation.ConfigureAllButtons(_hubInterface);
        }

        private void OnBountyChanged(string bountyId, int progress, bool accepted, bool completed)
        {
            RefreshBountyBoard();
        }

        private void RefreshBountyBoard()
        {
            if (_bountyManager is null || _bountyList is null || _bountyStatus is null)
                return;

            foreach (Node child in _bountyList.GetChildren())
            {
                _bountyList.RemoveChild(child);
                child.QueueFree();
            }

            if (_bountyManager.DailyBounties.Count == 0)
            {
                _bountyStatus.Text = "Daily contracts are being prepared...";
                return;
            }

            _bountyStatus.Text = "Accept a contract to track its progress.";
            foreach (BountyManager.BountyDefinition bounty in _bountyManager.DailyBounties)
            {
                (int progress, bool accepted, bool completed) = _bountyManager.GetState(bounty.Id);
                var row = new HBoxContainer();
                var details = new Label
                {
                    Text = $"{bounty.Description}  {progress}/{bounty.TargetAmount}  |  {bounty.RewardXP} XP",
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    AutowrapMode = TextServer.AutowrapMode.WordSmart
                };
                row.AddChild(details);

                var acceptButton = new Button
                {
                    Text = completed ? "COMPLETE" : accepted ? "TRACKING" : "ACCEPT",
                    Disabled = accepted || completed,
                    CustomMinimumSize = new Vector2(104.0f, 38.0f)
                };
                acceptButton.Pressed += () => AcceptBountyAsync(bounty.Id);
                row.AddChild(acceptButton);
                _bountyList.AddChild(row);
            }
            UiNavigation.ConfigureAllButtons(GetNode<CanvasLayer>("HubInterface"));
        }

        private async void AcceptBountyAsync(string bountyId)
        {
            if (_bountyManager is null)
                throw new InvalidOperationException("BountyManager is unavailable.");

            if (!await _bountyManager.AcceptBountyAsync(bountyId))
                GD.PushError($"[SS Alluvion] Could not accept daily contract '{bountyId}'.");
        }

        public int GetCurrentPoints()
        {
            SaveManager saveManager = GetTree().Root.GetNodeOrNull<SaveManager>("SaveManager")
                ?? throw new InvalidOperationException("SaveManager autoload is unavailable.");
            return saveManager.CurrentData.TotalCurrency;
        }

        public Task<bool> AddPoints(int amount)
        {
            if (amount <= 0)
                throw new ArgumentOutOfRangeException(nameof(amount));

            return LootRewardManager.Instance.DepositPointsAsync(amount);
        }

        public Task<bool> SpendPoints(int amount)
        {
            if (amount <= 0)
                throw new ArgumentOutOfRangeException(nameof(amount));

            return LootRewardManager.Instance.SpendPointsAsync(amount);
        }

        private void OpenHangar()
        {
            if (_hangarPanel is not null && GodotObject.IsInstanceValid(_hangarPanel))
                return;
            if (_hubInterface is null)
                throw new InvalidOperationException("Hub interface is unavailable.");

            _hangarPanel = new AegisHangarPanel { Name = "AegisHangarPanel" };
            _hangarPanel.Closed += OnHangarClosed;
            _hubInterface.AddChild(_hangarPanel);
        }

        private void OnHangarClosed()
        {
            if (_hangarPanel is not null && GodotObject.IsInstanceValid(_hangarPanel))
                _hangarPanel.Closed -= OnHangarClosed;
            _hangarPanel = null;
        }

        public void ExitToMainMenu()
        {
            GD.Print("[SS Alluvion] Regresando al menú principal.");
            GlobalManager.Instance.SetState(GameState.MainMenu);
            SceneTransitionManager.Instance.TransitionToMainMenu();
        }
    }
}
