using System;
using System.Collections.Generic;
using Godot;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace ConquerOfDarkness;

public enum Style
{
    PixelArt,
    CellShade,
    LowPoly
}

public partial class StyleManager : Node
{
    private const string PixelMainPath = "res://Shaders/Styles/pixel_art_main.gdshader";
    private const string PixelOutlinePath = "res://Shaders/Styles/pixel_art_outline.gdshader";
    private const string PixelBloomPath = "res://Shaders/Styles/pixel_art_bloom.gdshader";
    private const string CellMainPath = "res://Shaders/Styles/cell_shade_main.gdshader";
    private const string CellOutlinePath = "res://Shaders/Styles/cell_shade_outline.gdshader";
    private const string LowPolyMainPath = "res://Shaders/Styles/low_poly_main.gdshader";

    private readonly Dictionary<ulong, Material?> _originalMaterials = new();
    private Style? _currentStyle;

    [Signal]
    public delegate void StyleChangedEventHandler(int style);

    public Style? CurrentStyle => _currentStyle;

    public override void _Ready()
    {
        GetTree().SceneChanged += OnSceneChanged;
    }

    public override void _ExitTree()
    {
        GetTree().SceneChanged -= OnSceneChanged;
        RestoreOriginalMaterials();
    }

    public void ApplyStyle(Style style)
    {
        if (!Enum.IsDefined(style))
            throw new ArgumentOutOfRangeException(nameof(style), "Unsupported visual style.");

        ShaderMaterial material = CreateStyleMaterial(style);
        ShaderMaterial? outline = style switch
        {
            Style.PixelArt => LoadMaterial(PixelOutlinePath),
            Style.CellShade => LoadMaterial(CellOutlinePath),
            _ => null
        };
        ShaderMaterial? bloom = style == Style.PixelArt
            ? LoadMaterial(PixelBloomPath)
            : null;

        _currentStyle = style;
        if (GetTree().CurrentScene is Node scene)
            ApplyRecursively(scene, material, outline, bloom);

        PixelArtRenderer? renderer = GetNodeOrNull<PixelArtRenderer>("/root/PixelArtRenderer");
        renderer?.SetEnabled(style == Style.PixelArt);
        EmitSignal(SignalName.StyleChanged, (int)style);
    }

    private void OnSceneChanged()
    {
        if (_currentStyle is { } style)
            ApplyStyle(style);
    }

    private static ShaderMaterial CreateStyleMaterial(Style style)
    {
        string path = style switch
        {
            Style.PixelArt => PixelMainPath,
            Style.CellShade => CellMainPath,
            Style.LowPoly => LowPolyMainPath,
            _ => throw new ArgumentOutOfRangeException(nameof(style))
        };
        return LoadMaterial(path);
    }

    private static ShaderMaterial LoadMaterial(string path)
    {
        Shader? shader = GD.Load<Shader>(path);
        if (shader is null)
            throw new InvalidOperationException($"Could not load style shader '{path}'.");

        return new ShaderMaterial { Shader = shader };
    }

    private void ApplyRecursively(
        Node node,
        ShaderMaterial material,
        ShaderMaterial? outline,
        ShaderMaterial? bloom)
    {
        if (node is PointCloudRenderer pointCloud)
            pointCloud.SetStyleMode(GetPointLineStyleMode(_currentStyle));
        else if (node is LineChainRenderer lineChain)
            lineChain.SetStyleMode(GetPointLineStyleMode(_currentStyle));

        if (node is MeshInstance3D meshInstance)
        {
            if (meshInstance.IsInGroup("MutagenVisual"))
            {
                if (meshInstance.MaterialOverride is ShaderMaterial mutationMaterial)
                {
                    mutationMaterial.SetShaderParameter(
                        "style_mode",
                        GetPointLineStyleMode(_currentStyle));
                }
            }
            else
            {
                ulong instanceId = meshInstance.GetInstanceId();
                if (!_originalMaterials.ContainsKey(instanceId))
                    _originalMaterials.Add(instanceId, meshInstance.MaterialOverride);

                ShaderMaterial perMeshMaterial = (ShaderMaterial)material.Duplicate();
                if (outline is not null)
                {
                    ShaderMaterial outlinePass = (ShaderMaterial)outline.Duplicate();
                    if (bloom is not null)
                        outlinePass.NextPass = (ShaderMaterial)bloom.Duplicate();
                    perMeshMaterial.NextPass = outlinePass;
                }

                meshInstance.MaterialOverride = perMeshMaterial;
            }
        }

        foreach (Node child in node.GetChildren())
            ApplyRecursively(child, material, outline, bloom);
    }

    private static int GetPointLineStyleMode(Style? style) => style switch
    {
        Style.CellShade => 0,
        Style.PixelArt => 1,
        Style.LowPoly => 2,
        _ => 0
    };

    private void RestoreOriginalMaterials()
    {
        foreach (Node node in GetTree().Root.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            if (node is MeshInstance3D meshInstance &&
                _originalMaterials.TryGetValue(meshInstance.GetInstanceId(), out Material? original))
            {
                meshInstance.MaterialOverride = original;
            }
        }

        _originalMaterials.Clear();
    }
}
