using System;
using Godot;

namespace Sinerys.Visuals;

[GlobalClass]
public partial class TacticalCamera : Camera3D
{
    [Export]
    public NodePath TargetPath { get; set; } = new("..");

    [Export(PropertyHint.Range, "0.1,30.0,0.1")]
    public float FollowSpeed { get; private set; } = 5.0f;

    [Export(PropertyHint.Range, "0.1,30.0,0.1")]
    public float ZoomSpeed { get; private set; } = 10.0f;

    [Export]
    public Vector3 TargetOffset { get; set; } = new(0.0f, 12.0f, -8.0f);

    private Node3D? _target;
    private Node3D? _lockOnTarget;
    private float _targetFov = 75.0f;

    public override void _Ready()
    {
        _target = GetNodeOrNull<Node3D>(TargetPath);
        if (_target is null)
        {
            GD.PushError($"{nameof(TacticalCamera)} could not find its target at '{TargetPath}'.");
            SetProcess(false);
            return;
        }

        _targetFov = Fov;
        GlobalPosition = _target.GlobalPosition + TargetOffset;
        Vector3 lookDirection = _target.GlobalPosition - GlobalPosition;
        if (lookDirection.LengthSquared() > Mathf.Epsilon)
        {
            LookAt(_target.GlobalPosition, Vector3.Up);
        }
    }

    public override void _Process(double delta)
    {
        if (_target is null || !GodotObject.IsInstanceValid(_target))
        {
            return;
        }

        float dt = Mathf.Max(0.0f, (float)delta);
        float followWeight = 1.0f - Mathf.Exp(-Mathf.Max(0.0f, FollowSpeed) * dt);
        float zoomWeight = 1.0f - Mathf.Exp(-Mathf.Max(0.0f, ZoomSpeed) * dt);
        Vector3 desiredPosition = _target.GlobalPosition + TargetOffset;
        Node3D focusTarget = _lockOnTarget is not null &&
            GodotObject.IsInstanceValid(_lockOnTarget) &&
            _lockOnTarget.IsInsideTree()
                ? _lockOnTarget
                : _target;
        Vector3 lookDirection = focusTarget.GlobalPosition - desiredPosition;

        if (lookDirection.LengthSquared() > Mathf.Epsilon)
        {
            Transform3D desiredTransform = new(
                Basis.LookingAt(lookDirection, Vector3.Up),
                desiredPosition);
            GlobalTransform = GlobalTransform.InterpolateWith(desiredTransform, followWeight);
        }
        else
        {
            GlobalPosition = GlobalPosition.Lerp(desiredPosition, followWeight);
        }

        Fov = Mathf.Lerp(Fov, _targetFov, zoomWeight);
    }

    public void SwitchTarget(Node3D newTarget, Vector3 newOffset, float newFov = 75.0f)
    {
        ArgumentNullException.ThrowIfNull(newTarget);
        if (!float.IsFinite(newFov) || newFov < 1.0f || newFov > 179.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(newFov), "FOV must be between 1 and 179 degrees.");
        }

        _target = newTarget;
        TargetOffset = newOffset;
        _targetFov = newFov;
    }

    public void SetLockOnTarget(Node3D? target)
    {
        _lockOnTarget = target;
    }
}
