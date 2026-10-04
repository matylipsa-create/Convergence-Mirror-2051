using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class VehicleController : MobileEntityController
{
    [Export]
    public NodePath TurretPath { get; set; } = new("Turret");

    [Export]
    public float TurretTurnSpeed { get; set; } = 5.0f;

    private Node3D? _turret;

    public override void _Ready()
    {
        base._Ready();
        _turret = GetNodeOrNull<Node3D>(TurretPath);
    }

    public override void _Process(double delta)
    {
        if (_turret is null || Target is null || !GodotObject.IsInstanceValid(Target))
        {
            return;
        }

        Vector3 aimPoint = Target.GlobalPosition;
        aimPoint.Y = _turret.GlobalPosition.Y;
        Vector3 direction = aimPoint - _turret.GlobalPosition;
        if (direction.LengthSquared() <= 0.000001f)
        {
            return;
        }

        float targetYaw = Mathf.Atan2(-direction.X, -direction.Z);
        float turnWeight = 1.0f - Mathf.Exp(-Mathf.Max(TurretTurnSpeed, 0.0f) * (float)delta);
        Vector3 rotation = _turret.GlobalRotation;
        rotation.Y = Mathf.LerpAngle(rotation.Y, targetYaw, turnWeight);
        _turret.GlobalRotation = rotation;
    }
}
