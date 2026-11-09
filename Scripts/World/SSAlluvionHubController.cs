using Godot;
using System;
using System.Threading.Tasks;
using Convergence.Core;
using Convergence.UI;
using Sinerys.Core.Persistence;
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

        public override void _Ready()
        {
            BuildHubInterface();
            _bountyManager = BountyManager.Instance;
            _bountyManager.BountyChanged += OnBountyChanged;
            RefreshBountyBoard();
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
        }

        private void BuildHubInterface()
        {
            var layer = new CanvasLayer { Name = "HubInterface" };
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

            var simulatorButton = new Button
            {
                Text = "OPEN SHOOTING SIMULATOR",
                CustomMinimumSize = new Vector2(400.0f, 44.0f)
            };
            simulatorButton.Pressed += GlobalManager.Instance.OpenShootingGallery;
            layout.AddChild(simulatorButton);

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
            GD.Print($"[SS Alluvion] Entrando al módulo: {module}");
        }

        public void SetModule(HubModule module) => EnterModule(module);

        public void EnterLounge()
        {
            GD.Print("[SS Alluvion] Sala de Estar: Aquí puedes gestionar tu tripulación y ver el estado del Omniverso.");
            GD.Print("[SS Alluvion] El Lobby P2P está desactivado por falta de red local. Próximamente.");
        }

        public void ExitToMainMenu()
        {
            GD.Print("[SS Alluvion] Regresando al menú principal.");
            Error error = GetTree().ChangeSceneToFile("res://Scenes/UI/MainMenu.tscn");
            if (error != Error.Ok)
            {
                GD.PushError($"[SS Alluvion] No se pudo volver al menú principal: {error}.");
            }
        }
    }
}
