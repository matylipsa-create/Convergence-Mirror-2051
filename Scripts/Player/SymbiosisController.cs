using System;
using System.Collections.Generic;
using Godot;
using ConquerOfDarkness;
using Convergence.Modes.Horde;
using Convergence.Visuals;

namespace Convergence.Player;

public enum FormState
{
    PilotHuman,
    AegisLight,
    AegisMedium,
    AegisHeavy
}

[GlobalClass]
public partial class SymbiosisController : Node
{
    private const int MaxVisibleHarpoonAttachments = 8;

    private readonly record struct FormProfile(
        float Height,
        float Speed,
        float Scale,
        string Description);

    private static readonly IReadOnlyDictionary<FormState, FormProfile> Profiles =
        new Dictionary<FormState, FormProfile>
        {
            [FormState.PilotHuman] = new(2.0f, 6.0f, 1.0f, "Piloto humano. Frágil pero ágil."),
            [FormState.AegisLight] = new(3.5f, 10.0f, 1.75f, "AEGIS Ligero. Velocidad y precisión."),
            [FormState.AegisMedium] = new(4.8f, 8.5f, 2.4f, "AEGIS Medio. Equilibrio táctico."),
            [FormState.AegisHeavy] = new(6.0f, 7.0f, 3.0f, "AEGIS Pesado. Poder bruto y resistencia.")
        };

    [Export]
    public FormState CurrentState { get; private set; } = FormState.PilotHuman;

    [Export]
    public NodePath PlayerBodyPath { get; set; } = new("..");

    [Export]
    public NodePath FormVisualPath { get; set; } = new("../SymbiosisVisual");

    [Export]
    public NodePath CollisionShapePath { get; set; } = new("../CollisionShape3D");

    [Export]
    public ShaderMaterial? ToonMaterial { get; set; }

    private PlayerController? _playerBody;
    private Node3D? _formVisual;
    private VoxelAnimator? _voxelAnimator;
    private CollisionShape3D? _collisionShape;
    private CapsuleShape3D? _capsuleShape;
    private ShaderMaterial? _armorMaterial;
    private ShaderMaterial? _inkMaterial;
    private MeshInstance3D? _harpoonCore;
    private Tween? _formTween;
    private readonly List<MeshInstance3D> _harpoonAttachments = new();
    private float _fusionTimeRemaining;
    private float _inkTime;
    private int _harpoonHits;

    [Export(PropertyHint.Range, "0.1,2.0,0.05")]
    public float FusionEffectSeconds { get; set; } = 0.55f;

    [Signal]
    public delegate void FormChangedEventHandler(int formState, float height, float speed);

    [Signal]
    public delegate void HarpoonIntegratedEventHandler(int totalIntegrated);

    public float MovementSpeedMultiplier { get; private set; } = 1.0f;
    public bool HasIntegratedHarpoon => _harpoonHits > 0;
    public int IntegratedHarpoonCount => _harpoonHits;

    public override void _Ready()
    {
        _playerBody = GetNodeOrNull<PlayerController>(PlayerBodyPath)
            ?? throw new InvalidOperationException($"Symbiosis player path '{PlayerBodyPath}' is invalid.");
        _formVisual = GetNodeOrNull<Node3D>(FormVisualPath)
            ?? throw new InvalidOperationException($"Symbiosis visual path '{FormVisualPath}' is invalid.");
        _voxelAnimator = GetNodeOrNull<VoxelAnimator>("../SymbiosisVisual/VoxelAnimator")
            ?? throw new InvalidOperationException("Symbiosis requires its VoxelAnimator child.");
        _collisionShape = GetNodeOrNull<CollisionShape3D>(CollisionShapePath)
            ?? throw new InvalidOperationException(
                $"Symbiosis collision path '{CollisionShapePath}' is invalid.");
        _capsuleShape = _collisionShape.Shape as CapsuleShape3D
            ?? throw new InvalidOperationException("Symbiosis requires a CapsuleShape3D collision.");

        if (!float.IsFinite(FusionEffectSeconds) || FusionEffectSeconds <= 0.0f)
            throw new InvalidOperationException("Fusion effect duration must be finite and positive.");

        BuildFormVisual();
        CallDeferred(nameof(InitializeInitialForm));
    }

    private void InitializeInitialForm()
    {
        ApplyForm(CurrentState, animate: false);
        GD.Print($"[Symbiosis] Pilot-to-A.E.G.I.S. symbiosis ready. State: {CurrentState}.");
    }

    public override void _Process(double delta)
    {
        if (_fusionTimeRemaining > 0.0f)
        {
            _fusionTimeRemaining = Mathf.Max(0.0f, _fusionTimeRemaining - (float)delta);
            float pulse = 0.35f + (Mathf.Sin(_fusionTimeRemaining * 32.0f) + 1.0f) * 0.4f;
            if (_inkMaterial is not null)
                _inkMaterial.SetShaderParameter("emission_energy", pulse);
        }

        if (CurrentState != FormState.PilotHuman && _inkMaterial is not null)
        {
            _inkTime += (float)delta;
            _inkMaterial.SetShaderParameter(
                "emission_energy",
                0.55f + (Mathf.Sin(_inkTime * 2.4f) + 1.0f) * 0.25f);
        }
    }

    public void TransformTo(FormState newState)
    {
        if (!Profiles.ContainsKey(newState))
            throw new ArgumentOutOfRangeException(nameof(newState));
        if (newState == CurrentState)
            return;

        CurrentState = newState;
        ApplyForm(newState, animate: true);
    }

    public void ToggleTransformation()
    {
        FormState nextState = CurrentState switch
        {
            FormState.PilotHuman => FormState.AegisLight,
            FormState.AegisLight => FormState.AegisMedium,
            FormState.AegisMedium => FormState.AegisHeavy,
            FormState.AegisHeavy => FormState.PilotHuman,
            _ => throw new InvalidOperationException($"Unsupported symbiosis state: {CurrentState}.")
        };
        TransformTo(nextState);
    }

    public void OnHarpoonHit(Vector3 harpoonPosition)
    {
        if (!IsFinite(harpoonPosition))
            throw new ArgumentOutOfRangeException(nameof(harpoonPosition));

        _harpoonHits = checked(_harpoonHits + 1);
        AnimateHarpoonIntegration(harpoonPosition, _harpoonHits);
        FindHordeLootSystem()?.OnHarpoonCombo();
        EmitSignal(SignalName.HarpoonIntegrated, _harpoonHits);
        GD.Print("[Symbiosis] Harpoon impact absorbed into the A.E.G.I.S. chassis.");
    }

    private void ApplyForm(FormState state, bool animate)
    {
        FormProfile profile = Profiles[state];
        Node3D formVisual = _formVisual
            ?? throw new InvalidOperationException("Symbiosis visual is unavailable.");
        VoxelAnimator voxelAnimator = _voxelAnimator
            ?? throw new InvalidOperationException("Symbiosis animator is unavailable.");
        MovementSpeedMultiplier = profile.Speed / Profiles[FormState.PilotHuman].Speed;
        _playerBody!.ApplySymbiosisProfile(profile.Height, profile.Scale);
        formVisual.Position = new Vector3(
            formVisual.Position.X,
            profile.Height * 0.5f,
            formVisual.Position.Z);
        bool retracting = animate && state == FormState.PilotHuman;
        formVisual.Visible = state != FormState.PilotHuman || retracting;
        voxelAnimator.SetAnimating(state != FormState.PilotHuman || retracting);

        Vector3 targetScale = Vector3.One * profile.Scale;
        if (animate)
        {
            if (_formTween is not null && GodotObject.IsInstanceValid(_formTween))
                _formTween.Kill();

            if (!retracting)
                formVisual.Scale = targetScale * 0.08f;
            _formTween = CreateTween();
            _formTween.SetTrans(retracting
                    ? Tween.TransitionType.Cubic
                    : Tween.TransitionType.Back)
                .SetEase(retracting ? Tween.EaseType.In : Tween.EaseType.Out)
                .TweenProperty(
                    formVisual,
                    new NodePath("scale"),
                    retracting ? Vector3.Zero : targetScale,
                    FusionEffectSeconds);
            if (retracting)
            {
                _formTween.TweenCallback(Callable.From(() =>
                {
                    if (CurrentState == FormState.PilotHuman && GodotObject.IsInstanceValid(formVisual))
                    {
                        formVisual.Visible = false;
                        voxelAnimator.SetAnimating(false);
                    }
                }));
            }
            _fusionTimeRemaining = FusionEffectSeconds;
        }
        else
        {
            formVisual.Scale = targetScale;
        }

        ApplyFormVisibility();
        GD.Print($"[Symbiosis] Fusion: {profile.Description}");
        GD.Print($"[Symbiosis] Scale: {profile.Scale:F2} | Height: {profile.Height:F1}m | Speed: {profile.Speed:F1}");
        EmitSignal(SignalName.FormChanged, (int)state, profile.Height, profile.Speed);
    }

    private void BuildFormVisual()
    {
        ShaderMaterial toonTemplate = ToonMaterial
            ?? throw new InvalidOperationException("Symbiosis requires a toon material resource.");

        _armorMaterial = (ShaderMaterial)toonTemplate.Duplicate();
        _armorMaterial.SetShaderParameter("albedo_color", new Color(0.12f, 0.2f, 0.24f));
        _armorMaterial.SetShaderParameter("metallic", 0.82f);
        _armorMaterial.SetShaderParameter("roughness", 0.24f);

        _inkMaterial = (ShaderMaterial)toonTemplate.Duplicate();
        _inkMaterial.SetShaderParameter("albedo_color", new Color(0.025f, 0.035f, 0.055f));
        _inkMaterial.SetShaderParameter("metallic", 0.25f);
        _inkMaterial.SetShaderParameter("roughness", 0.2f);
        _inkMaterial.SetShaderParameter("emission_color", new Color(0.08f, 0.83f, 0.78f));
        _inkMaterial.SetShaderParameter("emission_energy", 0.7f);

        AddArmorPlate("Torso", new Vector3(0.78f, 0.9f, 0.36f), new Vector3(0.0f, 0.0f, 0.0f));
        AddArmorPlate("LeftShoulder", new Vector3(0.42f, 0.35f, 0.42f), new Vector3(-0.55f, 0.42f, 0.0f));
        AddArmorPlate("RightShoulder", new Vector3(0.42f, 0.35f, 0.42f), new Vector3(0.55f, 0.42f, 0.0f));
        AddArmorPlate("LeftForearm", new Vector3(0.24f, 0.6f, 0.28f), new Vector3(-0.42f, -0.15f, 0.0f));
        AddArmorPlate("RightForearm", new Vector3(0.24f, 0.6f, 0.28f), new Vector3(0.42f, -0.15f, 0.0f));
        AddArmorPlate("LeftLeg", new Vector3(0.3f, 0.7f, 0.34f), new Vector3(-0.2f, -0.82f, 0.0f));
        AddArmorPlate("RightLeg", new Vector3(0.3f, 0.7f, 0.34f), new Vector3(0.2f, -0.82f, 0.0f));
        AddInkTrace("SpineInk", new Vector3(0.055f, 1.45f, 0.035f), new Vector3(0.0f, 0.0f, -0.21f));
        AddInkTrace("ChestInk", new Vector3(0.46f, 0.045f, 0.035f), new Vector3(0.0f, 0.06f, 0.2f));

        MeshInstance3D core = CreateMesh(
            "AegisCore",
            new SphereMesh { Radius = 0.13f, Height = 0.26f },
            new Vector3(0.0f, 0.0f, 0.22f),
            _inkMaterial);
        _formVisual!.AddChild(core);
        _harpoonCore = core;
    }

    private void AddArmorPlate(string name, Vector3 size, Vector3 position)
    {
        MeshInstance3D plate = CreateMesh(name, new BoxMesh { Size = size }, position, _armorMaterial!);
        _formVisual!.AddChild(plate);
    }

    private void AddInkTrace(string name, Vector3 size, Vector3 position)
    {
        MeshInstance3D trace = CreateMesh(name, new BoxMesh { Size = size }, position, _inkMaterial!);
        _formVisual!.AddChild(trace);
    }

    private MeshInstance3D CreateMesh(string name, Mesh mesh, Vector3 position, Material material)
    {
        var instance = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = position,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        };
        instance.AddToGroup("PointCloudTargets");
        return instance;
    }

    private void AnimateHarpoonIntegration(Vector3 worldPosition, int hitNumber)
    {
        if (_harpoonAttachments.Count >= MaxVisibleHarpoonAttachments)
            return;

        Node3D visual = _formVisual!;
        Vector3 attachmentPosition = new(
            (hitNumber % 2 == 0 ? 1.0f : -1.0f) * (0.44f + (hitNumber % 3) * 0.06f),
            0.15f + (hitNumber % 4) * 0.16f,
            -0.22f);
        MeshInstance3D fragment = CreateMesh(
            $"IntegratedHarpoon{hitNumber}",
            new BoxMesh { Size = new Vector3(0.08f, 0.72f, 0.12f) },
            visual.ToLocal(worldPosition),
            _inkMaterial!);
        fragment.Rotation = new Vector3(0.0f, 0.0f, hitNumber % 2 == 0 ? -0.35f : 0.35f);
        visual.AddChild(fragment);
        _harpoonAttachments.Add(fragment);

        Tween absorption = CreateTween();
        absorption.SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.InOut)
            .TweenProperty(fragment, new NodePath("position"), attachmentPosition, 0.42f);
        absorption.Parallel().TweenProperty(
            fragment,
            new NodePath("scale"),
            new Vector3(1.0f, 0.12f, 0.55f),
            0.42f);
        _harpoonCore!.Scale = Vector3.One * 1.6f;
        Tween corePulse = CreateTween();
        corePulse.TweenProperty(_harpoonCore, new NodePath("scale"), Vector3.One, 0.3f);

        ApplyFormVisibility();
    }

    private void ApplyFormVisibility()
    {
        foreach (MeshInstance3D attachment in _harpoonAttachments)
            attachment.Visible = CurrentState != FormState.PilotHuman;
    }

    private HordeLootAndScoringSystem? FindHordeLootSystem()
    {
        Node? node = GetTree().GetFirstNodeInGroup(HordeLootAndScoringSystem.HordeGroupName);
        return node is HordeLootAndScoringSystem lootSystem &&
               GodotObject.IsInstanceValid(lootSystem)
            ? lootSystem
            : null;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
