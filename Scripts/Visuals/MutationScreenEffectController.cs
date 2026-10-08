using System;
using Godot;
using Sinerys.Vision.Progression;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class MutationScreenEffectController : ColorRect
{
    private static readonly StringName TensionParameter = new("tension");
    private static readonly StringName CorruptionParameter = new("corruption");
    private static readonly StringName UltimateStrengthParameter = new("ultimate_strength");
    private static readonly NodePath UltimateProperty =
        new("shader_parameter/ultimate_strength");

    private const float UltimateFadeSeconds = 0.8f;
    private const float VisibilityThreshold = 0.01f;

    private ShaderMaterial? _material;
    private Orchestrator? _orchestrator;
    private MutagenSystem? _mutagens;
    private Tween? _ultimateTween;
    private float _tension;
    private float _corruption;
    private float _ultimateStrength;
    private int _lastCorruptionPercent = -1;

    public override void _Ready()
    {
        _material = Material as ShaderMaterial
            ?? throw new InvalidOperationException(
                "Mutation screen effect requires its screen-grade ShaderMaterial.");
        _orchestrator = GetNode<Orchestrator>("/root/Orchestrator");
        _mutagens = GetNode<MutagenSystem>("/root/MutagenSystem");
        _orchestrator.CrisisTensionChanged += OnTensionChanged;
        _mutagens.EveChanged += OnEveChanged;
        _mutagens.MutagenActivated += OnMutagenActivated;

        OnTensionChanged(_orchestrator.CrisisTension);
        OnEveChanged(_mutagens.CurrentEve, _mutagens.MaxEve);
    }

    public override void _ExitTree()
    {
        if (_orchestrator is not null && GodotObject.IsInstanceValid(_orchestrator))
            _orchestrator.CrisisTensionChanged -= OnTensionChanged;
        if (_mutagens is not null && GodotObject.IsInstanceValid(_mutagens))
        {
            _mutagens.EveChanged -= OnEveChanged;
            _mutagens.MutagenActivated -= OnMutagenActivated;
        }

        _ultimateTween?.Kill();
        _ultimateTween = null;
    }

    private void OnTensionChanged(float tension)
    {
        _tension = Mathf.Clamp(tension, 0.0f, 1.0f);
        _material?.SetShaderParameter(TensionParameter, _tension);
        UpdateVisibility();
    }

    private void OnEveChanged(float current, float maximum)
    {
        float depletion = maximum > 0.0f
            ? Mathf.Clamp(1.0f - current / maximum, 0.0f, 1.0f)
            : 0.0f;
        int corruptionPercent = Mathf.RoundToInt(depletion * 100.0f);
        if (corruptionPercent == _lastCorruptionPercent)
            return;

        _lastCorruptionPercent = corruptionPercent;
        _corruption = corruptionPercent / 100.0f;
        _material?.SetShaderParameter(CorruptionParameter, _corruption);
        UpdateVisibility();
    }

    private void OnMutagenActivated(string mutagenId, int level)
    {
        if (level == 5)
            TriggerUltimate();
    }

    private void TriggerUltimate()
    {
        if (_material is null)
            return;

        _ultimateTween?.Kill();
        _ultimateStrength = 1.0f;
        _material.SetShaderParameter(UltimateStrengthParameter, _ultimateStrength);
        Visible = true;
        _ultimateTween = CreateTween();
        _ultimateTween.TweenProperty(
            _material,
            UltimateProperty,
            0.0f,
            UltimateFadeSeconds);
        _ultimateTween.TweenCallback(Callable.From(OnUltimateFadeCompleted));
    }

    private void OnUltimateFadeCompleted()
    {
        _ultimateStrength = 0.0f;
        _ultimateTween = null;
        UpdateVisibility();
    }

    private void UpdateVisibility()
    {
        Visible = _tension >= VisibilityThreshold ||
            _corruption >= VisibilityThreshold ||
            _ultimateStrength >= VisibilityThreshold;
    }
}
