using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Convergence.Core;
using Convergence.Visuals;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.Binders;

public partial class AegisAssemblyBinder : Node3D, ISynapseAgent
{
    private const string BaseMaterialPath = "res://Assets/Materials/AegisBase.tres";
    private const string ToonMaterialPath = "res://Assets/Materials/ToonMaterial.tres";
    private readonly Dictionary<string, ShaderMaterial> _materials = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<MeshInstance3D> _generatedParts = new();
    private Node3D? _importedModel;
    private bool _initialized;

    [Export]
    public string ShapesCatalogPath { get; set; } = "res://Data/Aegis/shapes_catalog.json";

    [Export]
    public string PalettePath { get; set; } = "res://Data/Aegis/art_direction_palette.json";

    [Export]
    public string ImportedModelScenePath { get; set; } = string.Empty;

    [Export]
    public Vector3 ImportedModelScale { get; set; } = new(2.2f, 2.2f, 2.2f);

    public Node3D? ImportedModel => _importedModel;

    public string AgentName => "Aegis_Assembly_Synapse";
    public AgentBias Bias => AgentBias.Performance;
    public bool IsActive { get; set; } = true;

    public override void _Ready()
    {
        AIOrchestrator orchestrator = AIOrchestrator.Instance
            ?? throw new InvalidOperationException("AegisAssemblyBinder requires the AIOrchestrator autoload.");
        orchestrator.RegisterAgent(this);
    }

    public override void _ExitTree()
    {
        AIOrchestrator.Instance?.UnregisterAgent(this);
    }

    public void InitializeSynapse()
    {
        if (_initialized)
            return;

        ShapeCatalog catalog = ReadJson<ShapeCatalog>(ShapesCatalogPath);
        ArtDirectionPalette palette = ReadJson<ArtDirectionPalette>(PalettePath);
        if (catalog.ChassisParts is null || catalog.ChassisParts.Count == 0)
            throw new InvalidDataException($"Shape catalog '{ShapesCatalogPath}' contains no chassis parts.");
        if (palette.Palette is null)
            throw new InvalidDataException($"Art palette '{PalettePath}' contains no palette colors.");

        SaveManager saveManager = GetNodeOrNull<SaveManager>("/root/SaveManager")
            ?? throw new InvalidOperationException("AEGIS assembly requires the SaveManager autoload.");
        string selectedColorKey = saveManager.CurrentData.AegisColor;
        if (!palette.Palette.TryGetValue(selectedColorKey, out string? selectedColorHex) ||
            string.IsNullOrWhiteSpace(selectedColorHex))
        {
            throw new InvalidDataException(
                $"Saved AEGIS color '{selectedColorKey}' is not defined in palette '{PalettePath}'.");
        }

        if (!string.IsNullOrWhiteSpace(ImportedModelScenePath))
        {
            if (!IsValidScale(ImportedModelScale))
                throw new InvalidDataException("Imported AEGIS model scale must be finite and positive.");

            PackedScene modelScene = GD.Load<PackedScene>(ImportedModelScenePath)
                ?? throw new InvalidDataException(
                    $"Could not load imported AEGIS model '{ImportedModelScenePath}'.");
            ShaderMaterial toonBase = GD.Load<ShaderMaterial>(ToonMaterialPath)
                ?? throw new InvalidDataException($"Could not load Toon material '{ToonMaterialPath}'.");
            Node importedNode = modelScene.Instantiate();
            if (importedNode is not Node3D importedModel)
            {
                importedNode.Free();
                throw new InvalidDataException(
                    $"Imported AEGIS model '{ImportedModelScenePath}' must have a Node3D root.");
            }

            importedModel.Name = "ImportedAegisModel";
            importedModel.Scale = ImportedModelScale;
            ToonModelInstance.ApplyMaterial(
                importedModel,
                ToonModelInstance.CreateTintedMaterial(toonBase, ParseColor(selectedColorHex)));
            ToonModelInstance.PlayIdleAnimation(importedModel);
            AddChild(importedModel);
            _importedModel = importedModel;
            _initialized = true;
            IsActive = false;
            GD.Print($"[{AgentName}] Modelo importado integrado desde '{ImportedModelScenePath}'.");
            return;
        }

        ShaderMaterial baseMaterial = GD.Load<ShaderMaterial>(BaseMaterialPath)
            ?? throw new InvalidDataException($"Could not load AEGIS base material '{BaseMaterialPath}'.");

        var partIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ChassisPart? part in catalog.ChassisParts)
        {
            if (part is null)
                throw new InvalidDataException("Chassis part entries cannot be null.");

            string partId = part.Id ?? string.Empty;
            if (string.IsNullOrWhiteSpace(partId) || !partIds.Add(partId))
                throw new InvalidDataException("Chassis part IDs must be non-empty and unique.");

            string colorKey = part.PaletteColor ?? string.Empty;
            if (string.IsNullOrWhiteSpace(colorKey) ||
                !palette.Palette.TryGetValue(colorKey, out string? colorHex) ||
                string.IsNullOrWhiteSpace(colorHex))
            {
                throw new InvalidDataException(
                    $"Chassis part '{partId}' references unknown palette color '{colorKey}'.");
            }

            string materialColorKey = string.Equals(colorKey, "steel_blue", StringComparison.OrdinalIgnoreCase)
                ? selectedColorKey
                : colorKey;
            if (!palette.Palette.TryGetValue(materialColorKey, out string? materialColorHex) ||
                string.IsNullOrWhiteSpace(materialColorHex))
            {
                throw new InvalidDataException(
                    $"Chassis part '{partId}' resolves to unknown palette color '{materialColorKey}'.");
            }

            Mesh mesh = CreateMesh(part, partId);
            var meshInstance = new MeshInstance3D
            {
                Name = partId,
                Mesh = mesh,
                Position = ReadPosition(part, partId)
            };
            meshInstance.MaterialOverride = GetMaterial(baseMaterial, materialColorKey, materialColorHex);
            AddChild(meshInstance);
            _generatedParts.Add(meshInstance);
        }

        _initialized = true;
        IsActive = false;
        GD.Print($"[{AgentName}] Ensambladas {_generatedParts.Count} piezas desde JSON.");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
    }

    public void ShutdownSynapse()
    {
        if (_importedModel is not null && GodotObject.IsInstanceValid(_importedModel))
            _importedModel.QueueFree();
        _importedModel = null;
        foreach (MeshInstance3D part in _generatedParts)
        {
            if (GodotObject.IsInstanceValid(part))
                part.QueueFree();
        }

        _generatedParts.Clear();
        _materials.Clear();
        _initialized = false;
    }

    private ShaderMaterial GetMaterial(ShaderMaterial baseMaterial, string colorKey, string colorHex)
    {
        if (_materials.TryGetValue(colorKey, out ShaderMaterial? material))
            return material;

        material = baseMaterial.Duplicate() as ShaderMaterial
            ?? throw new InvalidOperationException("Could not duplicate the AEGIS shader material.");
        material.ResourceLocalToScene = true;
        material.SetShaderParameter("albedo_color", ParseColor(colorHex));
        _materials.Add(colorKey, material);
        return material;
    }

    private static Mesh CreateMesh(ChassisPart part, string partId)
    {
        switch (part.Type ?? string.Empty)
        {
            case "BoxMesh":
                Vector3 size = ReadPositiveVector(part.Size, partId, "size");
                return new BoxMesh { Size = size };
            case "CylinderMesh":
                ValidatePositive(part.Radius, partId, "radius");
                ValidatePositive(part.Height, partId, "height");
                return new CylinderMesh
                {
                    TopRadius = part.Radius,
                    BottomRadius = part.Radius,
                    Height = part.Height,
                    RadialSegments = 12
                };
            case "SphereMesh":
                ValidatePositive(part.Radius, partId, "radius");
                return new SphereMesh
                {
                    Radius = part.Radius,
                    Height = part.Radius * 2.0f,
                    RadialSegments = 12,
                    Rings = 8
                };
            default:
                throw new InvalidDataException(
                    $"Chassis part '{partId}' uses unsupported mesh type '{part.Type}'.");
        }
    }

    private static Vector3 ReadPosition(ChassisPart part, string partId)
    {
        float[]? position = part.Position;
        if (position is null || position.Length != 3 ||
            !float.IsFinite(position[0]) ||
            !float.IsFinite(position[1]) ||
            !float.IsFinite(position[2]))
        {
            throw new InvalidDataException($"Chassis part '{partId}' must have a finite 3D position.");
        }

        return new Vector3(position[0], position[1], position[2]);
    }

    private static Vector3 ReadPositiveVector(float[]? values, string partId, string propertyName)
    {
        if (values is null || values.Length != 3)
            throw new InvalidDataException($"Chassis part '{partId}' requires three '{propertyName}' values.");

        ValidatePositive(values[0], partId, propertyName);
        ValidatePositive(values[1], partId, propertyName);
        ValidatePositive(values[2], partId, propertyName);
        return new Vector3(values[0], values[1], values[2]);
    }

    private static void ValidatePositive(float value, string partId, string propertyName)
    {
        if (!float.IsFinite(value) || value <= 0.0f)
            throw new InvalidDataException($"Chassis part '{partId}' has an invalid '{propertyName}'.");
    }

    private static bool IsValidScale(Vector3 scale) =>
        float.IsFinite(scale.X) && scale.X > 0.0f &&
        float.IsFinite(scale.Y) && scale.Y > 0.0f &&
        float.IsFinite(scale.Z) && scale.Z > 0.0f;

    private static Color ParseColor(string colorHex)
    {
        if (colorHex.Length != 7 || colorHex[0] != '#' ||
            !uint.TryParse(
                colorHex.AsSpan(1),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out uint rgb))
        {
            throw new InvalidDataException($"Palette color '{colorHex}' must use #RRGGBB format.");
        }

        return new Color(
            ((rgb >> 16) & 0xFF) / 255.0f,
            ((rgb >> 8) & 0xFF) / 255.0f,
            (rgb & 0xFF) / 255.0f);
    }

    private static T ReadJson<T>(string path) where T : class
    {
        if (string.IsNullOrWhiteSpace(path) || !Godot.FileAccess.FileExists(path))
            throw new FileNotFoundException($"Required AEGIS JSON file was not found: '{path}'.");

        using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read)
            ?? throw new IOException($"Could not open AEGIS JSON file '{path}'.");
        try
        {
            return JsonSerializer.Deserialize<T>(
                file.GetAsText(),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException($"AEGIS JSON file '{path}' is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"AEGIS JSON file '{path}' is invalid.", exception);
        }
    }

    private sealed class ShapeCatalog
    {
        public ShapeCatalog()
        {
        }

        [JsonPropertyName("chassis_parts")]
        public List<ChassisPart?>? ChassisParts { get; set; } = new();
    }

    private sealed class ChassisPart
    {
        public ChassisPart()
        {
        }

        public string? Id { get; set; } = string.Empty;
        public string? Type { get; set; } = string.Empty;
        public float[]? Size { get; set; } = Array.Empty<float>();
        public float Radius { get; set; }
        public float Height { get; set; }
        public float[]? Position { get; set; } = Array.Empty<float>();

        [JsonPropertyName("palette_color")]
        public string? PaletteColor { get; set; } = string.Empty;
    }

    private sealed class ArtDirectionPalette
    {
        public ArtDirectionPalette()
        {
        }

        public Dictionary<string, string?>? Palette { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);
    }
}
