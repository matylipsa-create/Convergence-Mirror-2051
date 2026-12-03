using Godot;

namespace Sinerys.Vision.Combat;

[GlobalClass]
public partial class PlayerController : CharacterBody3D
{
    public override void _Ready()
    {
        GD.PushWarning(
            "[Legacy FPS PlayerController] Neutralized: " +
            "Scripts/Player/PlayerController.cs owns gameplay.");
        ProcessMode = ProcessModeEnum.Disabled;
        SetProcess(false);
        SetPhysicsProcess(false);
        SetProcessInput(false);
        SetProcessUnhandledInput(false);
        QueueFree();
    }
}
