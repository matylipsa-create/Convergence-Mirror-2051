using Godot;
using System;

namespace Convergence.Visuals;

[GlobalClass]
public partial class VoxelAnimator : Node
{
    [Export]
    public NodePath TargetPath { get; set; } = new("..");

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float FloatAmplitude { get; set; } = 0.08f;

    [Export(PropertyHint.Range, "0.1,10.0,0.1")]
    public float FloatSpeed { get; set; } = 1.8f;

    private Node3D? _target;
    private Vector3 _startPosition;
    private float _time;
    private bool _isAnimating;

    public override void _Ready()
    {
        _target = GetNodeOrNull<Node3D>(TargetPath)
            ?? throw new InvalidOperationException($"VoxelAnimator target path '{TargetPath}' is invalid.");
        ValidateSettings();
        _startPosition = _target.Position;
        SetProcess(false);
    }

    public void SetAnimating(bool active)
    {
        if (_target is null)
            throw new InvalidOperationException("VoxelAnimator is not ready.");
        if (_isAnimating == active)
            return;

        _isAnimating = active;
        if (active)
        {
            _startPosition = _target.Position;
            SetProcess(true);
        }
        else
        {
            SetProcess(false);
        }
    }

    public override void _Process(double delta)
    {
        if (_target is null)
            return;

        _time += (float)delta * FloatSpeed;
        _target.Position = _startPosition +
            Vector3.Up * (Mathf.Sin(_time) * FloatAmplitude);
    }

    private void ValidateSettings()
    {
        if (!float.IsFinite(FloatAmplitude) || FloatAmplitude < 0.0f ||
            !float.IsFinite(FloatSpeed) || FloatSpeed <= 0.0f)
        {
            throw new InvalidOperationException("VoxelAnimator settings must be finite and in range.");
        }
    }
}
