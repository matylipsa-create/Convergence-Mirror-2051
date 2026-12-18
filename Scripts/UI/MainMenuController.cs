using System;
using System.Globalization;
using Godot;
using ConquerOfDarkness;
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
        private Button _pveButton = null!;
        private Button _pvpveButton = null!;
        private Button _hubButton = null!;
        private Button _exitButton = null!;
        private Button _optionsButton = null!;
        private Button _hostButton = null!;
        private Button _joinButton = null!;
        private Button _inviteButton = null!;
        private Button _localButton = null!;
        private LineEdit _addressInput = null!;
        private LineEdit _portInput = null!;
        private Label _networkStatus = null!;
        private P2PNetworkManager? _networkManager;

        public override void _Ready()
        {
            _createPilotButton = GetNode<Button>("CreatePilotButton");
            _campaignButton = GetNode<Button>("CampaignButton");
            _hordeButton = GetNode<Button>("HordeButton");
            _pveButton = GetNode<Button>("PvEButton");
            _pvpveButton = GetNode<Button>("PvPvEButton");
            _hubButton = GetNode<Button>("ShelterButton");
            _exitButton = GetNode<Button>("ExitButton");
            _optionsButton = GetNode<Button>("OptionsButton");
            _hostButton = GetNode<Button>("HostButton");
            _joinButton = GetNode<Button>("JoinButton");
            _inviteButton = GetNode<Button>("InviteButton");
            _localButton = GetNode<Button>("LocalButton");
            _addressInput = GetNode<LineEdit>("AddressInput");
            _portInput = GetNode<LineEdit>("PortInput");
            _networkStatus = GetNode<Label>("NetworkStatus");
            _addressInput.Text = FindLocalAddress();
            _networkStatus.Text = "SOLO LOCAL // LAN requiere IP/puerto accesible; sin matchmaking/NAT.";

            _createPilotButton.Pressed += OnCreatePilotPressed;
            _campaignButton.Pressed += OnCampaignPressed;
            _hordeButton.Pressed += OnHordePressed;
            _pveButton.Pressed += OnPvEPressed;
            _pvpveButton.Pressed += OnPvPvEPressed;
            _hubButton.Pressed += OnHubPressed;
            _exitButton.Pressed += OnExitPressed;
            _optionsButton.Pressed += OnOptionsPressed;
            _hostButton.Pressed += OnHostPressed;
            _joinButton.Pressed += OnJoinPressed;
            _inviteButton.Pressed += OnInvitePressed;
            _localButton.Pressed += OnLocalPressed;
            UiNavigation.Configure(
                this,
                new[]
                {
                    _createPilotButton, _campaignButton, _hordeButton, _pveButton,
                    _pvpveButton, _hubButton, _hostButton, _joinButton, _inviteButton,
                    _localButton, _optionsButton, _exitButton
                },
                _createPilotButton);
            Callable.From(InitializePersistentNetworkManager).CallDeferred();
        }

        public override void _ExitTree()
        {
            if (_networkManager is null || !GodotObject.IsInstanceValid(_networkManager))
                return;

            _networkManager.ConnectionStateChanged -= OnNetworkStateChanged;
            _networkManager.NetworkError -= OnNetworkError;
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

        private void OnPvEPressed()
        {
            GlobalManager.Instance.SetMode(Sinerys.Vision.Core.GameMode.PortalCombat);
            GlobalManager.Instance.SetState(GameState.Combat);
            SceneTransitionManager.Instance.TransitionTo(
                "res://Scenes/World/MainGameplay.tscn",
                TransitionType.PortalSwirl,
                0.8f);
        }

        private void OnExitPressed()
        {
            GetTree().Quit();
        }

        private void OnOptionsPressed()
        {
            Error error = GetTree().ChangeSceneToFile("res://Scenes/UI/Options.tscn");
            if (error != Error.Ok)
                GD.PushError($"[MainMenu] Could not open options: {error}.");
        }

        private void OnHubPressed()
        {
            Launch(GameModeLaunch.SSAlluvion);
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

        private void EnsurePersistentNetworkManager()
        {
            Node root = GetTree().Root;
            Node3D? networkPlayers = root.GetNodeOrNull<Node3D>("NetworkPlayers");
            if (networkPlayers is null)
            {
                networkPlayers = new Node3D { Name = "NetworkPlayers" };
                root.AddChild(networkPlayers);
            }

            P2PNetworkManager? manager = P2PNetworkManager.Instance;
            if (manager is null)
            {
                PackedScene networkScene =
                    GD.Load<PackedScene>("res://Scenes/Networking/P2PNetworkManager.tscn")
                    ?? throw new InvalidOperationException("The P2P network scene could not be loaded.");
                manager = networkScene.Instantiate<P2PNetworkManager>();
                manager.Name = "P2PNetworkManager";
            }

            if (manager.GetParent() is null)
                root.AddChild(manager);
            else if (manager.GetParent() != root)
                manager.Reparent(root);
            manager.RemotePlayersPath = new NodePath("../NetworkPlayers");
            _networkManager = manager;
        }

        private void InitializePersistentNetworkManager()
        {
            EnsurePersistentNetworkManager();
            NetworkManager.ConnectionStateChanged += OnNetworkStateChanged;
            NetworkManager.NetworkError += OnNetworkError;
            UpdateNetworkStatus(NetworkManager.IsNetworkActive);
        }

        private void OnHostPressed()
        {
            if (!TryReadPort(out int port))
                return;

            _addressInput.Text = FindLocalAddress();
            Error result = NetworkManager.StartHost(port);
            if (result != Error.Ok)
            {
                _networkStatus.Text =
                    $"No se pudo crear la sala ({result}). El juego sigue disponible en solo local.";
                return;
            }

            UpdateNetworkStatus(true);
        }

        private void OnJoinPressed()
        {
            if (!TryReadPort(out int port))
                return;

            string address = _addressInput.Text.Trim();
            int separator = address.LastIndexOf(':');
            if (separator > 0 &&
                address.IndexOf(':') == separator &&
                int.TryParse(
                    address.Substring(separator + 1),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int invitePort) &&
                invitePort is >= 1 and <= 65535)
            {
                port = invitePort;
                address = address.Substring(0, separator);
            }
            if (string.IsNullOrWhiteSpace(address))
            {
                _networkStatus.Text = "Ingresá la IP del anfitrión; solo local sigue disponible.";
                return;
            }

            Error result = NetworkManager.JoinHost(address, port);
            _networkStatus.Text = result == Error.Ok
                ? "Conectando a la sala; podés seguir jugando en solo local."
                : $"No se pudo unir ({result}). El juego sigue disponible en solo local.";
        }

        private void OnInvitePressed()
        {
            if (!NetworkManager.IsHost)
            {
                _networkStatus.Text = "Creá una sala antes de copiar la invitación.";
                return;
            }

            if (!TryReadPort(out int port))
                return;

            string address = _addressInput.Text.Trim();
            DisplayServer.ClipboardSet($"{address}:{port}");
            _networkStatus.Text =
                $"Invitación copiada: {address}:{port} // LAN/IP directa; sin matchmaking ni NAT.";
        }

        private void OnLocalPressed()
        {
            NetworkManager.DisconnectPeer();
            _networkStatus.Text = "SOLO LOCAL ACTIVO // las rutas de juego siguen disponibles.";
        }

        private bool TryReadPort(out int port)
        {
            if (int.TryParse(
                    _portInput.Text,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out port) &&
                port is >= 1 and <= 65535)
            {
                return true;
            }

            _networkStatus.Text = "El puerto debe ser un número entre 1 y 65535.";
            return false;
        }

        private void OnNetworkStateChanged(bool connected) => UpdateNetworkStatus(connected);

        private void OnNetworkError(string message)
        {
            _networkStatus.Text = $"Red: {message} // el juego sigue disponible en solo local.";
        }

        private void UpdateNetworkStatus(bool connected)
        {
            _networkStatus.Text = !connected
                ? "SOLO LOCAL // LAN requiere IP/puerto accesible; sin matchmaking/NAT."
                : NetworkManager.IsHost
                    ? $"SALA LAN ACTIVA // {_addressInput.Text}:{_portInput.Text}"
                    : "CONECTADO A SALA LAN.";
        }

        private P2PNetworkManager NetworkManager =>
            _networkManager
            ?? throw new InvalidOperationException("The lobby network manager is not initialized.");

        private static string FindLocalAddress()
        {
            foreach (string address in IP.GetLocalAddresses())
            {
                if (!address.Contains(':') &&
                    !address.StartsWith("127.", StringComparison.Ordinal) &&
                    !address.StartsWith("169.254.", StringComparison.Ordinal))
                {
                    return address;
                }
            }

            return "127.0.0.1";
        }
    }
}
