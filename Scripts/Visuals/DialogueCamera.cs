using System;
using Godot;

namespace Sinerys.Visuals;

[GlobalClass]
public partial class DialogueCamera : Camera3D
{
    [Export]
    public NodePath TargetAPath { get; set; } = new();

    [Export]
    public NodePath TargetBPath { get; set; } = new();

    [Export(PropertyHint.Range, "0.05,2,0.05")]
    public float TransitionSeconds { get; private set; } = 0.45f;

    private Node3D _targetA = null!;
    private Node3D _targetB = null!;
    private Transform3D _gameplayTransform;
    private Tween? _transitionTween;
    private bool _hasTargetB;
    private bool _isCutsceneActive;

    public override void _Ready()
    {
        _targetA = GetNodeOrNull<Node3D>(TargetAPath)
            ?? throw new InvalidOperationException(
                $"{nameof(DialogueCamera)} could not resolve '{TargetAPath}'.");
        _targetB = GetNodeOrNull<Node3D>(TargetBPath)
            ?? throw new InvalidOperationException(
                $"{nameof(DialogueCamera)} could not resolve '{TargetBPath}'.");
        if (!float.IsFinite(TransitionSeconds) || TransitionSeconds <= 0.0f)
            throw new InvalidOperationException($"{nameof(TransitionSeconds)} must be positive.");

        _gameplayTransform = GlobalTransform;
        Current = true;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
            return;

        if (key.Keycode == Key.C)
        {
            Node3D speaker = _hasTargetB ? _targetB : _targetA;
            _hasTargetB = !_hasTargetB;
            TriggerDialogueShot(speaker);
        }
        else if (key.Keycode == Key.Escape && _isCutsceneActive)
        {
            ResetToGameplay();
        }
    }

    public void TriggerDialogueShot(Node3D speaker, float customFov = 45.0f)
    {
        ArgumentNullException.ThrowIfNull(speaker);
        if (!GodotObject.IsInstanceValid(speaker))
            throw new ArgumentException("The dialogue speaker must be a live scene node.", nameof(speaker));
        if (!float.IsFinite(customFov) || customFov < 1.0f || customFov > 179.0f)
            throw new ArgumentOutOfRangeException(nameof(customFov), "FOV must be between 1 and 179 degrees.");

        _isCutsceneActive = true;
        Vector3 targetPosition = speaker.GlobalPosition + Vector3.Up * 1.2f;
        Vector3 offset = speaker.GlobalBasis * new Vector3(1.2f, 0.5f, 2.0f);
        Vector3 shotPosition = speaker.GlobalPosition + offset;
        Transform3D shotTransform = new(
            Basis.LookingAt(targetPosition - shotPosition, Vector3.Up),
            shotPosition);

        Tween tween = StartTransition();
        tween.TweenProperty(this, "global_transform", shotTransform, TransitionSeconds)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "fov", customFov, TransitionSeconds)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
    }

    public void ResetToGameplay()
    {
        _isCutsceneActive = false;
        Tween tween = StartTransition();
        tween.TweenProperty(this, "global_transform", _gameplayTransform, TransitionSeconds)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "fov", 75.0f, TransitionSeconds)
            .SetTrans(Tween.TransitionType.Sine)
            .SetEase(Tween.EaseType.Out);
    }

    private Tween StartTransition()
    {
        if (_transitionTween is not null && GodotObject.IsInstanceValid(_transitionTween))
            _transitionTween.Kill();

        _transitionTween = CreateTween().SetParallel();
        return _transitionTween;
    }
}
