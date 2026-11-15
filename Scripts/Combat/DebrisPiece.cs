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

        AddToGroup("PhysicsDebris");
        SceneTreeTimer timer = GetTree().CreateTimer(LifetimeSeconds);
        timer.Timeout += QueueFree;
    }

    public void Launch(Vector3 inheritedVelocity, Vector3 impulse, Vector3 angularVelocity)
    {
        if (!IsInsideTree())
            throw new System.InvalidOperationException("Debris must be in the scene tree before launch.");
        if (!IsFinite(inheritedVelocity) || !IsFinite(impulse) || !IsFinite(angularVelocity))
            throw new System.ArgumentOutOfRangeException(nameof(impulse), "Debris velocities must be finite.");

        LinearVelocity = inheritedVelocity;
        AngularVelocity = angularVelocity;
        if (impulse.LengthSquared() > 0.0f)
            ApplyCentralImpulse(impulse);
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
