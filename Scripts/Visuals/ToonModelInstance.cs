using System;
using Godot;

namespace Convergence.Visuals;

[GlobalClass]
public partial class ToonModelInstance : Node3D
{
    private Color _albedoColor = Colors.White;
    private ShaderMaterial? _runtimeMaterial;

    [Export]
    public PackedScene? ModelScene { get; set; }

    [Export]
    public ShaderMaterial? ToonMaterial { get; set; }

    [Export]
    public Vector3 ModelScale { get; set; } = Vector3.One;

    [Export]
    public Color AlbedoColor
    {
        get => _albedoColor;
        set
        {
            _albedoColor = value;
            _runtimeMaterial?.SetShaderParameter("albedo_color", value);
        }
    }

    public Node3D? ModelInstance { get; private set; }

    public override void _Ready()
    {
        if (ModelScene is null || ToonMaterial is null)
            throw new InvalidOperationException("Toon model scene and material are required.");
        if (!IsValidScale(ModelScale))
            throw new InvalidOperationException("Toon model scale must be finite and positive.");

        Node instance = ModelScene.Instantiate();
        if (instance is not Node3D model)
        {
            instance.Free();
            throw new InvalidOperationException("Imported model root must be a Node3D.");
        }

        model.Scale = ModelScale;
        _runtimeMaterial = CreateTintedMaterial(ToonMaterial, _albedoColor);
        ApplyMaterial(model, _runtimeMaterial);
        PlayIdleAnimation(model);
        AddChild(model);
        ModelInstance = model;
    }

    public static ShaderMaterial CreateTintedMaterial(ShaderMaterial source, Color tint)
    {
        ArgumentNullException.ThrowIfNull(source);
        ShaderMaterial material = source.Duplicate() as ShaderMaterial
            ?? throw new InvalidOperationException("Could not duplicate the Toon shader material.");
        material.ResourceLocalToScene = true;
        material.SetShaderParameter("albedo_color", tint);
        return material;
    }

    public static void ApplyMaterial(Node root, ShaderMaterial material)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(material);

        if (root is MeshInstance3D meshInstance && meshInstance.Mesh is not null)
            meshInstance.MaterialOverride = material;

        foreach (Node child in root.GetChildren())
            ApplyMaterial(child, material);
    }

    public static void PlayIdleAnimation(Node root)
    {
        ArgumentNullException.ThrowIfNull(root);

        if (root is AnimationPlayer animationPlayer)
        {
            foreach (StringName animationName in animationPlayer.GetAnimationList())
            {
                if (!string.Equals(animationName.ToString(), "idle", StringComparison.OrdinalIgnoreCase))
                    continue;

                animationPlayer.Play(animationName);
                break;
            }
        }

        foreach (Node child in root.GetChildren())
            PlayIdleAnimation(child);
    }

    private static bool IsValidScale(Vector3 scale) =>
        float.IsFinite(scale.X) && scale.X > 0.0f &&
        float.IsFinite(scale.Y) && scale.Y > 0.0f &&
        float.IsFinite(scale.Z) && scale.Z > 0.0f;
}
