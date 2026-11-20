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

namespace Convergence.World
{
    public enum HubModule
    {
        None,
        Shelter,
        Administration,
        Research,
        Hangar,
        Engineering
    }

    public partial class SSAlluvionHubController : Node3D
    {
        [Export] public HubModule CurrentModule { get; private set; } = HubModule.Shelter;

        private BountyManager? _bountyManager;
        private VBoxContainer? _bountyList;
        private Label? _bountyStatus;
        private Label? _breachStatus;
        private BreachEventManager? _breachEventManager;
        private CanvasLayer? _hubInterface;
        private ShopUI? _shopUi;
        private Label? _moduleTitle;
        private OptionButton? _missionSelector;
        private Button? _deployMissionButton;
        private CampaignManager? _campaignManager;
        private readonly List<int> _missionNodeIds = new();

        public override void _Ready()
        {
            BuildHubInterface();
            _bountyManager = BountyManager.Instance;
            _campaignManager = CampaignManager.Instance;
            _bountyManager.BountyChanged += OnBountyChanged;
            RefreshBountyBoard();
            RefreshMissionSelector();
            _breachEventManager = GetNodeOrNull<BreachEventManager>("BreachEventManager")
                ?? throw new InvalidOperationException("Hub requires a BreachEventManager child.");
            _breachEventManager.StatusChanged += OnBreachStatusChanged;
            OnBreachStatusChanged(_breachEventManager.StatusText);
            UiNavigation.ConfigureAllButtons(GetNode<CanvasLayer>("HubInterface"));
            GD.Print("[SS Alluvion] Hub inicializado. Bienvenido a bordo, Portador.");
        }

        public override void _ExitTree()
        {
            if (_bountyManager is not null && GodotObject.IsInstanceValid(_bountyManager))
                _bountyManager.BountyChanged -= OnBountyChanged;
            if (_breachEventManager is not null && GodotObject.IsInstanceValid(_breachEventManager))
                _breachEventManager.StatusChanged -= OnBreachStatusChanged;
            if (_shopUi is not null && GodotObject.IsInstanceValid(_shopUi))
                _shopUi.Closed -= OnShopClosed;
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

            var lobbyButton = new Button
            {
                Text = "LOBBY P2P",
                CustomMinimumSize = new Vector2(196.0f, 44.0f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            lobbyButton.Pressed += EnterLounge;
            serviceButtons.AddChild(lobbyButton);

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

            var moduleNav = new HBoxContainer();
            moduleNav.AddThemeConstantOverride("separation", 8);
            layout.AddChild(moduleNav);
            string[] moduleLabels = { "FIELD SHELTER", "ADMIN", "R&D", "HANGAR", "ENGINEERING" };
            for (int moduleIndex = 0; moduleIndex < moduleLabels.Length; moduleIndex++)
            {
                int capturedIndex = moduleIndex;
                var moduleButton = new Button
                {
                    Text = moduleLabels[moduleIndex],
                    ToggleMode = true,
                    ButtonPressed = capturedIndex == 0,
                    CustomMinimumSize = new Vector2(110.0f, 38.0f),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
                };
                moduleButton.Pressed += () => EnterModule((HubModule)(capturedIndex + 1));
                moduleNav.AddChild(moduleButton);
            }

            _moduleTitle = new Label
            {
                Text = "FIELD SHELTER  //  OPERATIONS",
                HorizontalAlignment = HorizontalAlignment.Center
            };
            layout.AddChild(_moduleTitle);

            _breachStatus = new Label
            {
                Text = "BREACH // Loading event clock...",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            layout.AddChild(_breachStatus);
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

        private void OnBreachStatusChanged(string status)
        {
            if (_breachStatus is not null)
                _breachStatus.Text = status;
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

        public void EnterModule(HubModule module)
        {
            if (!System.Enum.IsDefined(module))
            {
                GD.PushWarning($"[SS Alluvion] Módulo inválido: {module}.");
                return;
            }

            CurrentModule = module;
            string moduleName = module switch
            {
                HubModule.Shelter => "FIELD SHELTER",
                HubModule.Administration => "ADMINISTRATION",
                HubModule.Research => "RESEARCH",
                HubModule.Hangar => "HANGAR",
                HubModule.Engineering => "ENGINEERING",
                _ => "UNKNOWN"
            };
            _moduleTitle!.Text = $"{moduleName}  //  OPERATIONS";
            GD.Print($"[SS Alluvion] Entrando al módulo: {module}");
        }

        public void SetModule(HubModule module) => EnterModule(module);

        public void EnterLounge()
        {
            GD.Print("[SS Alluvion] Sala de Estar: Aquí puedes gestionar tu tripulación y ver el estado del Omniverso.");

            var lobbyDialog = new AcceptDialog
            {
                Title = "SS ALLUVION  //  LOBBY",
                DialogText = "El Lobby P2P requiere una segunda instancia.\nPróximamente en la versión final."
            };
            if (_hubInterface is not null)
                _hubInterface.AddChild(lobbyDialog);
            lobbyDialog.PopupCentered();
        }

        public void ExitToMainMenu()
        {
            GD.Print("[SS Alluvion] Regresando al menú principal.");
            GlobalManager.Instance.SetState(GameState.MainMenu);
            SceneTransitionManager.Instance.TransitionToMainMenu();
        }
    }
}
