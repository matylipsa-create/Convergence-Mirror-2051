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
        string Description,
        Color PalettePrimary,
        Color PaletteSecondary,
        float MobilityMultiplier,
        float DamageMultiplier,
        float ArmorMultiplier);

    private static readonly FormProfile PilotProfile =
        new(
            2.0f,
            6.0f,
            1.0f,
            "Piloto humano. Frágil pero ágil.",
            new Color(0.08f, 0.83f, 0.78f),
            new Color(0.025f, 0.035f, 0.055f),
            1.0f,
            1.0f,
            1.0f);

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
    public int AegisSlotIndex => AegisSyncSlotCatalog.GetSlotIndex(CurrentState);

    public override void _Ready()
    {
        AegisSyncSlotCatalog.EnsureLoaded();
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
        ApplyForm(CurrentState, animate: false, CurrentState);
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
        _ = GetProfile(newState);
        if (newState == CurrentState)
            return;

        FormState previousState = CurrentState;
        CurrentState = newState;
        ApplyForm(newState, animate: true, previousState);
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

    public int AegisPresetIndex
    {
        get
        {
            int slotIndex = AegisSlotIndex;
            return slotIndex < 0 ? 0 : slotIndex + 1;
        }
    }

    public string AegisPresetName
    {
        get
        {
            int slotIndex = AegisSlotIndex;
            return slotIndex < 0 ? "Piloto" : AegisSyncSlotCatalog.GetSlot(slotIndex).Label;
        }
    }

    public bool CycleAegisPreset()
    {
        int nextSlotIndex = (AegisSlotIndex + 1) % 3;
        TransformTo(AegisSyncSlotCatalog.GetSlot(nextSlotIndex).Form);
        return true;
    }

    public void ApplyAegisSyncSlot(in AegisSyncSlotDefinition slot) =>
        TransformTo(slot.Form);

    public void OnHarpoonHit(Vector3 harpoonPosition)
    {
        if (!IsFinite(harpoonPosition))
            throw new ArgumentOutOfRangeException(nameof(harpoonPosition));

        _harpoonHits = checked(_harpoonHits + 1);
        AnimateHarpoonIntegration(harpoonPosition, _harpoonHits);
        FindHordeLootSystem()?.OnHarpoonCombo();
        EmitSignal(SignalName.HarpoonIntegrated, _harpoonHits);
    }

    private void ApplyForm(FormState state, bool animate, FormState previousState)
    {
        FormProfile profile = GetProfile(state);
        Node3D formVisual = _formVisual
            ?? throw new InvalidOperationException("Symbiosis visual is unavailable.");
        VoxelAnimator voxelAnimator = _voxelAnimator
            ?? throw new InvalidOperationException("Symbiosis animator is unavailable.");
        PlayerController playerBody = _playerBody
            ?? throw new InvalidOperationException("Symbiosis player body is unavailable.");
        MovementSpeedMultiplier = profile.Speed / PilotProfile.Speed;
        _inkMaterial?.SetShaderParameter("emission_color", profile.PalettePrimary);
        _inkMaterial?.SetShaderParameter("shadow_color", profile.PaletteSecondary);
        playerBody.ApplyAegisSlotLoadout(
            profile.DamageMultiplier,
            profile.MobilityMultiplier,
            profile.ArmorMultiplier);
        playerBody.ApplySymbiosisProfile(profile.Height, profile.Scale);
        voxelAnimator.SetAnimating(false);
        bool retracting = animate && state == FormState.PilotHuman;
        formVisual.Visible = state != FormState.PilotHuman || retracting;

        Vector3 targetScale = Vector3.One * profile.Scale;
        if (animate)
        {
            if (_formTween is not null && GodotObject.IsInstanceValid(_formTween))
                _formTween.Kill();

            if (previousState == FormState.PilotHuman && !retracting)
                formVisual.Scale = targetScale * 0.08f;
            Vector3 visualPosition = formVisual.Position;
            visualPosition.Y = formVisual.Scale.Y;
            formVisual.Position = visualPosition;
            Vector3 targetPosition = visualPosition;
            targetPosition.Y = retracting ? 0.0f : targetScale.Y;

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
            _formTween.Parallel().TweenProperty(
                formVisual,
                new NodePath("position"),
                targetPosition,
                FusionEffectSeconds);
            if (retracting)
            {
                _formTween.Chain().TweenCallback(Callable.From(() =>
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
            Vector3 visualPosition = formVisual.Position;
            visualPosition.Y = targetScale.Y;
            formVisual.Position = visualPosition;
        }

        ApplyFormVisibility();
        if (state != previousState)
        {
            GD.Print(
                $"[Symbiosis] {profile.Description}: scale={profile.Scale:F2}, " +
                $"height={profile.Height:F1}m, speed={profile.Speed:F1}.");
        }
        EmitSignal(SignalName.FormChanged, (int)state, profile.Height, profile.Speed);
    }

    private void BuildFormVisual()
    {
        ShaderMaterial toonTemplate = ToonMaterial
            ?? throw new InvalidOperationException("Symbiosis requires a toon material resource.");

        _inkMaterial = (ShaderMaterial)toonTemplate.Duplicate();
        _inkMaterial.SetShaderParameter("albedo_color", new Color(0.025f, 0.035f, 0.055f));
        _inkMaterial.SetShaderParameter("metallic", 0.25f);
        _inkMaterial.SetShaderParameter("roughness", 0.2f);
        _inkMaterial.SetShaderParameter("emission_color", new Color(0.08f, 0.83f, 0.78f));
        _inkMaterial.SetShaderParameter("emission_energy", 0.7f);

        var mechaBuilder = new AegisMechaBuilder
        {
            Name = nameof(AegisMechaBuilder),
            ToonMaterial = toonTemplate
        };
        _formVisual!.AddChild(mechaBuilder);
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

    private static FormProfile GetProfile(FormState state)
    {
        if (state == FormState.PilotHuman)
            return PilotProfile;

        int slotIndex = AegisSyncSlotCatalog.GetSlotIndex(state);
        AegisSyncSlotDefinition slot = AegisSyncSlotCatalog.GetSlot(slotIndex);
        return new FormProfile(
            slot.Height,
            slot.Speed,
            slot.Scale,
            $"AEGIS {slot.Label}.",
            slot.PalettePrimary,
            slot.PaletteSecondary,
            slot.MobilityMultiplier,
            slot.DamageMultiplier,
            slot.ArmorMultiplier);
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
