using System;
using Godot;

namespace Sinerys.Vision.Progression;

[GlobalClass]
public partial class MutagenMutationVisual : Node
{
    private static readonly StringName EveDepletionParameter = new("eve_depletion");
    private static readonly StringName StrengthLevelParameter = new("strength_level");
    private const string StrengthMutagenId = "mutagen_strength";

    [Export]
    public NodePath VisualPath { get; set; } = new("../MutationVisual");

    private MeshInstance3D? _visual;
    private ShaderMaterial? _material;
    private MutagenSystem? _system;
    private int _lastEvePercent = -1;
    private int _strengthLevel;

    public override void _Ready()
    {
        _visual = GetNodeOrNull<MeshInstance3D>(VisualPath);
        _material = _visual?.MaterialOverride as ShaderMaterial;
        if (_visual is null || _material is null)
        {
            throw new InvalidOperationException(
                "Mutagen mutation visual requires a MeshInstance3D with a ShaderMaterial.");
        }

        _system = GetNode<MutagenSystem>("/root/MutagenSystem");
        _system.EveChanged += OnEveChanged;
        _system.MutagenActivated += OnMutagenActivated;
        _system.MutagenDeactivated += OnMutagenDeactivated;
        OnEveChanged(_system.CurrentEve, _system.MaxEve);

        if (_system.GetActiveEffectRemaining(StrengthMutagenId) > 0.0f)
            _strengthLevel = _system.GetLevel(StrengthMutagenId);
        UpdateStrengthParameter();
    }

    public override void _ExitTree()
    {
        if (_system is null || !GodotObject.IsInstanceValid(_system))
            return;

        _system.EveChanged -= OnEveChanged;
        _system.MutagenActivated -= OnMutagenActivated;
        _system.MutagenDeactivated -= OnMutagenDeactivated;
    }

    public void SetThirdPersonVisible(bool visible)
    {
        if (_visual is not null)
            _visual.Visible = visible;
    }

    private void OnEveChanged(float current, float maximum)
    {
        if (maximum <= 0.0f)
            return;

        float depletion = Mathf.Clamp(1.0f - current / maximum, 0.0f, 1.0f);
        int evePercent = Mathf.RoundToInt(depletion * 100.0f);
        if (evePercent == _lastEvePercent)
            return;

        _lastEvePercent = evePercent;
        _material?.SetShaderParameter(EveDepletionParameter, evePercent / 100.0f);
    }

    private void OnMutagenActivated(string mutagenId, int level)
    {
        if (mutagenId != StrengthMutagenId)
            return;

        _strengthLevel = level;
        UpdateStrengthParameter();
    }

    private void OnMutagenDeactivated(string mutagenId)
    {
        if (mutagenId != StrengthMutagenId)
            return;

        _strengthLevel = 0;
        UpdateStrengthParameter();
    }

    private void UpdateStrengthParameter() =>
        _material?.SetShaderParameter(
            StrengthLevelParameter,
            Mathf.Clamp(_strengthLevel / 5.0f, 0.0f, 1.0f));
}
