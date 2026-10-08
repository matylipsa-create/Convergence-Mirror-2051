using Godot;

namespace Sinerys.Vision.Progression;

[GlobalClass]
public partial class EveSyringe : Area3D
{
    [Export(PropertyHint.Range, "1.0,100.0,1.0")]
    public float EveAmount { get; set; } = 35.0f;

    private MutagenSystem? _mutagenSystem;

    public override void _Ready()
    {
        if (!float.IsFinite(EveAmount) || EveAmount <= 0.0f)
            throw new System.InvalidOperationException("EveAmount must be finite and greater than zero.");

        BodyEntered += OnBodyEntered;
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
    }

    private void OnBodyEntered(Node3D body)
    {
        if (!body.IsInGroup("Player") && !body.IsInGroup("player"))
            return;

        _mutagenSystem ??= GetNode<MutagenSystem>("/root/MutagenSystem");
        if (_mutagenSystem.TryRestoreEve(EveAmount))
            QueueFree();
    }
}
