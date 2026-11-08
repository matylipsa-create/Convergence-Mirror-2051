using Godot;
using System;

using Sinerys.Vision.World;

namespace Convergence.World
{
    public enum HubModule { Shelter, Administration, Research, Hangar, Engineering }

    public partial class SSAlluvionHubController : ShelterCampController
    {
        [Export] public HubModule CurrentModule { get; private set; } = HubModule.Shelter;

        public override void _Ready()
        {
            base._Ready();
            CurrentModule = HubModule.Shelter;
            GD.Print("[SS Alluvion] Hub initialized. Welcome aboard, Carrier.");
        }

        public void GoToModule(int index)
        {
            // Mapear índice 0-3 a nombres de módulos para logging
            string moduleName = index switch
            {
                0 => "Shelter",
                1 => "Administration",
                2 => "Research",
                3 => "Hangar/Engineering",
                _ => "Unknown"
            };
            GD.Print($"[SS Alluvion] Navigating to module index {index}: {moduleName}");
            // NOTA: No se llama a base.ShowModule() porque es 'private' en ShelterCampController.
            // El usuario puede acceder al ShelterCamp original si necesita la UI completa.
        }

        public void ExitToMainMenu()
        {
            GD.Print("[SS Alluvion] Returning to main menu.");
            GetTree().ChangeSceneToFile("res://Scenes/UI/MainMenu.tscn");
        }
    }
}
