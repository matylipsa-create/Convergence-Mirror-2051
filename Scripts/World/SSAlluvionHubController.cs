using Godot;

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

        private int _currentPoints;

        public override void _Ready()
        {
            GD.Print("[SS Alluvion] Hub inicializado. Bienvenido a bordo, Portador.");
        }

        public void AddPoints(int amount)
        {
            if (amount <= 0)
            {
                GD.PushWarning("[SS Alluvion] La cantidad de puntos a agregar debe ser positiva.");
                return;
            }

            _currentPoints += amount;
            GD.Print($"[SS Alluvion] +{amount} puntos. Total: {_currentPoints}");
        }

        public bool SpendPoints(int amount)
        {
            if (amount <= 0)
            {
                GD.PushWarning("[SS Alluvion] La cantidad de puntos a gastar debe ser positiva.");
                return false;
            }

            if (_currentPoints < amount)
            {
                GD.Print("[SS Alluvion] Puntos insuficientes.");
                return false;
            }

            _currentPoints -= amount;
            GD.Print($"[SS Alluvion] -{amount} puntos. Total: {_currentPoints}");
            return true;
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
