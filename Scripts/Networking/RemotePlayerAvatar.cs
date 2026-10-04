using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class RemotePlayerAvatar : Node3D
{
    [Export]
    public float InterpolationSpeed { get; set; } = 16.0f;

    private Vector3 _targetPosition;
    private float _targetYaw;

    public override void _Ready()
    {
        _targetPosition = GlobalPosition;
        _targetYaw = GlobalRotation.Y;
    }

    public void SetNetworkTarget(Vector3 position, float yaw)
    {
        _targetPosition = position;
        _targetYaw = yaw;
    }

    public override void _Process(double delta)
    {
        float weight = 1.0f - Mathf.Exp(-InterpolationSpeed * (float)delta);
        GlobalPosition = GlobalPosition.Lerp(_targetPosition, weight);
        Vector3 rotation = GlobalRotation;
        rotation.Y = Mathf.LerpAngle(rotation.Y, _targetYaw, weight);
        GlobalRotation = rotation;
    }
}
