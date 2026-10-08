using Godot;

namespace Sinerys.Vision.Progression;

[GlobalClass]
public partial class AmplifierStone : Area3D
{
    [Export]
    public string TargetMutagenId { get; set; } = string.Empty;

    [Export(PropertyHint.Range, "1,5,1")]
    public int Tier { get; set; } = 1;

    private MutagenSystem? _mutagenSystem;

    [Signal]
    public delegate void CollectedEventHandler(string mutagenId, int newLevel);

    public override void _Ready()
    {
        if (string.IsNullOrWhiteSpace(TargetMutagenId))
            throw new System.InvalidOperationException("TargetMutagenId must be configured.");
        if (Tier is < 1 or > 5)
            throw new System.InvalidOperationException("Amplifier stone tier must be between 1 and 5.");

        _mutagenSystem = GetNode<MutagenSystem>("/root/MutagenSystem");
        _ = _mutagenSystem.GetDefinition(TargetMutagenId);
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

        MutagenSystem system = _mutagenSystem
            ?? throw new System.InvalidOperationException("AmplifierStone was not initialized.");
        if (!system.ApplyAmplifierStone(TargetMutagenId, Tier))
            return;

        EmitSignal(SignalName.Collected, TargetMutagenId, system.GetLevel(TargetMutagenId));
        QueueFree();
    }
}
