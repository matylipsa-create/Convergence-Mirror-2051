using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class DebrisPiece : RigidBody3D
{
    [Export(PropertyHint.Range, "0.1,30.0,0.1")]
    public float LifetimeSeconds { get; set; } = 5.0f;

    public override void _Ready()
    {
        if (!float.IsFinite(LifetimeSeconds) || LifetimeSeconds <= 0.0f)
            throw new System.InvalidOperationException("Debris lifetime must be finite and positive.");

        SceneTreeTimer timer = GetTree().CreateTimer(LifetimeSeconds);
        timer.Timeout += QueueFree;
    }
}
