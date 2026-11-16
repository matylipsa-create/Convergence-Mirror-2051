using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Godot;

namespace Convergence.Visuals;

public partial class AegisMechaBuilder : Node3D
{
    [Export]
    public string PalettePath { get; set; } = "res://Data/Aegis/art_direction_palette.json";

    public ShaderMaterial? ToonMaterial { get; set; }

    private readonly Dictionary<string, Color> _palette = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ShaderMaterial> _materials = new(StringComparer.OrdinalIgnoreCase);

    public override void _Ready()
    {
        ShaderMaterial toonTemplate = ToonMaterial
            ?? throw new InvalidOperationException("AegisMechaBuilder requires a toon material.");
        if (string.IsNullOrWhiteSpace(PalettePath) || !Godot.FileAccess.FileExists(PalettePath))
            throw new FileNotFoundException($"Required AEGIS palette was not found: '{PalettePath}'.");

        using Godot.FileAccess file = Godot.FileAccess.Open(PalettePath, Godot.FileAccess.ModeFlags.Read)
            ?? throw new IOException($"Could not open AEGIS palette '{PalettePath}'.");
        using JsonDocument document = JsonDocument.Parse(file.GetAsText());
        if (!document.RootElement.TryGetProperty("palette", out JsonElement paletteElement) ||
            paletteElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"AEGIS palette '{PalettePath}' has no palette object.");
        }

        foreach (JsonProperty property in paletteElement.EnumerateObject())
        {
            string? hex = property.Value.ValueKind == JsonValueKind.String
                ? property.Value.GetString()
                : null;
            if (hex is null || !_palette.TryAdd(property.Name, ParseColor(hex)))
                throw new InvalidDataException($"AEGIS palette contains an invalid or duplicate color '{property.Name}'.");
        }

        AddBox("Torso", new Vector3(0.72f, 0.86f, 0.38f), new Vector3(0.0f, 0.05f, 0.0f), "steel_blue");
        AddBox("Pelvis", new Vector3(0.52f, 0.28f, 0.36f), new Vector3(0.0f, -0.52f, 0.0f), "ink");
        AddBox("Head", new Vector3(0.38f, 0.36f, 0.34f), new Vector3(0.0f, 0.68f, 0.0f), "steel_blue");
        AddBox("HeadCrest", new Vector3(0.16f, 0.28f, 0.2f), new Vector3(0.0f, 0.86f, 0.0f), "golden_accent");
        AddBox("Visor", new Vector3(0.26f, 0.08f, 0.04f), new Vector3(0.0f, 0.7f, -0.19f), "tech_cyan");
        AddBox("Backpack", new Vector3(0.46f, 0.56f, 0.24f), new Vector3(0.0f, 0.12f, 0.32f), "ink");
        AddSphere("ChestCore", 0.12f, new Vector3(0.0f, 0.12f, -0.24f), "tech_cyan");

        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * 0.58f;
            string sideName = side < 0 ? "Left" : "Right";
            AddBox($"{sideName}Shoulder", new Vector3(0.42f, 0.32f, 0.5f),
                new Vector3(x, 0.34f, 0.0f), "steel_blue");
            AddCylinder($"{sideName}UpperArm", 0.14f, 0.5f,
                new Vector3(side * 0.6f, -0.04f, 0.0f), "ink");
            AddBox($"{sideName}Forearm", new Vector3(0.3f, 0.42f, 0.34f),
                new Vector3(side * 0.64f, -0.42f, -0.01f), "steel_blue");
            AddSphere($"{sideName}HandJoint", 0.13f,
                new Vector3(side * 0.64f, -0.67f, -0.02f), "golden_accent");
            AddCylinder($"{sideName}Leg", 0.16f, 0.65f,
                new Vector3(side * 0.2f, -0.68f, 0.0f), "steel_blue");
            AddBox($"{sideName}Knee", new Vector3(0.34f, 0.18f, 0.38f),
                new Vector3(side * 0.2f, -0.64f, -0.02f), "golden_accent");
            AddBox($"{sideName}Foot", new Vector3(0.34f, 0.16f, 0.48f),
                new Vector3(side * 0.2f, -0.92f, -0.07f), "ink");
            AddBox($"{sideName}WeaponReceiver", new Vector3(0.24f, 0.2f, 0.44f),
                new Vector3(side * 0.6f, -0.2f, -0.3f), "ink");
            AddCylinder($"{sideName}WeaponBarrel", 0.075f, 0.56f,
                new Vector3(side * 0.6f, -0.2f, -0.65f), "steel_blue",
                new Vector3(Mathf.Pi * 0.5f, 0.0f, 0.0f));
            AddSphere($"{sideName}Muzzle", 0.09f,
                new Vector3(side * 0.6f, -0.2f, -0.95f), "tech_cyan");
        }
    }

    private void AddBox(string name, Vector3 size, Vector3 position, string colorKey)
    {
        AddPart(name, new BoxMesh { Size = size }, position, Vector3.Zero, colorKey);
    }

    private void AddCylinder(
        string name,
        float radius,
        float height,
        Vector3 position,
        string colorKey,
        Vector3 rotation = default)
    {
        AddPart(name, new CylinderMesh
        {
            TopRadius = radius,
            BottomRadius = radius,
            Height = height,
            RadialSegments = 12
        }, position, rotation, colorKey);
    }

    private void AddSphere(string name, float radius, Vector3 position, string colorKey)
    {
        AddPart(name, new SphereMesh
        {
            Radius = radius,
            Height = radius * 2.0f,
            RadialSegments = 12,
            Rings = 8
        }, position, Vector3.Zero, colorKey);
    }

    private void AddPart(string name, Mesh mesh, Vector3 position, Vector3 rotation, string colorKey)
    {
        if (!_palette.ContainsKey(colorKey))
            throw new InvalidDataException($"AEGIS palette '{PalettePath}' is missing color '{colorKey}'.");

        AddChild(new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = position,
            Rotation = rotation,
            MaterialOverride = GetMaterial(colorKey),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.On
        });
    }

    private ShaderMaterial GetMaterial(string colorKey)
    {
        if (_materials.TryGetValue(colorKey, out ShaderMaterial? material))
            return material;

        ShaderMaterial template = ToonMaterial
            ?? throw new InvalidOperationException("AegisMechaBuilder toon material is unavailable.");
        material = template.Duplicate() as ShaderMaterial
            ?? throw new InvalidOperationException("Could not duplicate the AEGIS toon material.");
        material.ResourceLocalToScene = true;
        Color color = _palette[colorKey];
        material.SetShaderParameter("albedo_color", color);
        material.SetShaderParameter("metallic", 0.68f);
        material.SetShaderParameter("roughness", 0.34f);
        material.SetShaderParameter("emission_color", colorKey == "tech_cyan" ? color : Colors.Black);
        material.SetShaderParameter("emission_energy", colorKey == "tech_cyan" ? 0.8f : 0.0f);
        _materials.Add(colorKey, material);
        return material;
    }

    private static Color ParseColor(string hex)
    {
        if (hex.Length != 7 || hex[0] != '#' ||
            !uint.TryParse(
                hex.AsSpan(1),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out uint rgb))
        {
            throw new InvalidDataException($"Palette color '{hex}' must use #RRGGBB format.");
        }

        return new Color(
            ((rgb >> 16) & 0xFF) / 255.0f,
            ((rgb >> 8) & 0xFF) / 255.0f,
            (rgb & 0xFF) / 255.0f);
    }
}
