using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Sinerys.Vision.Core;
using Sinerys.Vision.World;
using GodotFileAccess = Godot.FileAccess;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class ProceduralBiomeBinder : Node3D
{
    private const string BlueprintPath = "res://Data/Environments/biome_blueprints.json";
    private PlayerCenteredTerrainVisual? _terrainVisual;

    [Export]
    public string BiomeId { get; set; } = "pampa_mutada";

    [Export]
    public NodePath FloorMeshPath { get; set; } = new("../Floor/MeshInstance3D");

    public override void _Ready()
    {
        // Defer generation until the tree has finished setting up children;
        // adding nodes during _Ready makes Godot fail with
        // "Parent node is busy setting up children".
        CallDeferred(nameof(GenerateBiome), ResolveBiomeId());
    }

    private string ResolveBiomeId()
    {
        GlobalManager manager = GlobalManager.Instance;
        if (manager.CurrentMode != Sinerys.Vision.Core.GameMode.FFTCampaign)
            return BiomeId;

        MissionData? mission = JSONSyncManager.Instance?.GetAllMissions()
            .Find(item => item.Id == manager.CurrentMissionIndex);
        return mission is not null && !string.IsNullOrWhiteSpace(mission.BossBiomeId)
            ? mission.BossBiomeId
            : BiomeId;
    }
    public void GenerateBiome(string biomeId)
    {
        if (string.IsNullOrWhiteSpace(biomeId))
            throw new ArgumentException("Biome ID cannot be empty.", nameof(biomeId));

        BiomeDocument catalog = LoadBlueprints();
        BiomeBlueprint? biome = catalog.Biomes.Find(
            item => item.Id.Equals(biomeId, StringComparison.OrdinalIgnoreCase));
        if (biome is null)
            throw new InvalidDataException($"Biome '{biomeId}' is not defined in '{BlueprintPath}'.");
        if (biome.PropCount is < 0 or > 64 || biome.Seed == 0)
            throw new InvalidDataException($"Biome '{biomeId}' has invalid prop count or seed.");

        MeshInstance3D floor = GetNodeOrNull<MeshInstance3D>(FloorMeshPath)
            ?? throw new InvalidOperationException($"Biome floor path '{FloorMeshPath}' is invalid.");
        Color groundColor = ParseColor(biome.Ground, $"{biome.Id}.ground");
        floor.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = groundColor,
            Roughness = 0.92f
        };
        Node3D player = GetNodeOrNull<Node3D>("../Player")
            ?? throw new InvalidOperationException("The world scene requires a player for terrain visibility.");
        Node parent = GetParent()
            ?? throw new InvalidOperationException("The biome binder must be inside the world scene.");
        if (_terrainVisual is null || !GodotObject.IsInstanceValid(_terrainVisual))
            _terrainVisual = PlayerCenteredTerrainVisual.Attach(parent, player, floor);
        else
            _terrainVisual.RefreshMaterials(floor);

        Node3D? generatedProps = GetNodeOrNull<Node3D>("GeneratedProps");
        if (generatedProps is null)
        {
            generatedProps = new Node3D { Name = "GeneratedProps" };
            AddChild(generatedProps);
        }
        foreach (Node child in generatedProps.GetChildren())
        {
            generatedProps.RemoveChild(child);
            child.Free();
        }

        Vector3 scale = ToVector3(biome.PropScale, $"{biome.Id}.propScale");
        if (scale.X <= 0.0f || scale.Y <= 0.0f || scale.Z <= 0.0f)
            throw new InvalidDataException($"Biome '{biome.Id}' has non-positive prop scale.");

        var random = new RandomNumberGenerator { Seed = biome.Seed };
        Color propColor = ParseColor(biome.Prop, $"{biome.Id}.prop");
        Color accentColor = ParseColor(biome.Accent, $"{biome.Id}.accent");
        for (int index = 0; index < biome.PropCount; index++)
        {
            Mesh mesh = CreatePropMesh(biome.Shape, scale);
            var prop = new MeshInstance3D
            {
                Name = $"BiomeProp{index:D2}",
                Mesh = mesh,
                Position = new Vector3(
                    random.RandfRange(-42.0f, 42.0f),
                    scale.Y * 0.5f,
                    random.RandfRange(-42.0f, 42.0f)),
                Scale = new Vector3(
                    random.RandfRange(0.75f, 1.25f),
                    random.RandfRange(0.75f, 1.4f),
                    random.RandfRange(0.75f, 1.25f)),
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = index % 4 == 0 ? accentColor : propColor,
                    Roughness = 0.88f
                }
            };
            generatedProps.AddChild(prop);
        }
    }

    private static BiomeDocument LoadBlueprints()
    {
        if (!GodotFileAccess.FileExists(BlueprintPath))
            throw new FileNotFoundException($"Biome blueprints were not found: '{BlueprintPath}'.");
        try
        {
            BiomeDocument? document = JsonSerializer.Deserialize<BiomeDocument>(
                GodotFileAccess.GetFileAsString(BlueprintPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (document is null || document.SchemaVersion != 1 ||
                document.Biomes is null || document.Biomes.Count != 7)
                throw new InvalidDataException($"Biome blueprints '{BlueprintPath}' have no biome entries.");
            return document;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Biome blueprints '{BlueprintPath}' contain invalid JSON.", exception);
        }
    }

    private static Mesh CreatePropMesh(string shape, Vector3 size) =>
        shape.ToLowerInvariant() switch
        {
            "box" => new BoxMesh { Size = size },
            "sphere" => CreateSphereMesh(size),
            "cylinder" => new CylinderMesh
            {
                TopRadius = size.X * 0.5f,
                BottomRadius = size.X * 0.5f,
                Height = size.Y
            },
            _ => throw new InvalidDataException($"Biome blueprint uses unsupported shape '{shape}'.")
        };

    private static SphereMesh CreateSphereMesh(Vector3 size)
    {
        float diameter = Mathf.Max(size.X, Mathf.Max(size.Y, size.Z));
        return new SphereMesh { Radius = diameter * 0.5f, Height = diameter };
    }

    private static Vector3 ToVector3(float[]? values, string field)
    {
        if (values is not { Length: 3 } ||
            !float.IsFinite(values[0]) ||
            !float.IsFinite(values[1]) ||
            !float.IsFinite(values[2]))
            throw new InvalidDataException($"Biome field '{field}' must contain three finite numbers.");
        return new Vector3(values[0], values[1], values[2]);
    }

    private static Color ParseColor(string? value, string field)
    {
        if (value is null || value.Length != 7 || value[0] != '#' ||
            !byte.TryParse(value.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out byte red) ||
            !byte.TryParse(value.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out byte green) ||
            !byte.TryParse(value.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out byte blue))
            throw new InvalidDataException($"Biome color '{field}' is not a valid #RRGGBB value.");
        return new Color(red / 255.0f, green / 255.0f, blue / 255.0f);
    }

    private sealed class BiomeDocument
    {
        public BiomeDocument()
        {
        }

        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; }

        [JsonPropertyName("biomes")]
        public List<BiomeBlueprint> Biomes { get; set; } = new();
    }

    private sealed class BiomeBlueprint
    {
        public BiomeBlueprint()
        {
        }

        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("ground")]
        public string Ground { get; set; } = string.Empty;

        [JsonPropertyName("prop")]
        public string Prop { get; set; } = string.Empty;

        [JsonPropertyName("accent")]
        public string Accent { get; set; } = string.Empty;

        [JsonPropertyName("shape")]
        public string Shape { get; set; } = string.Empty;

        [JsonPropertyName("propCount")]
        public int PropCount { get; set; }

        [JsonPropertyName("propScale")]
        public float[] PropScale { get; set; } = Array.Empty<float>();

        [JsonPropertyName("seed")]
        public ulong Seed { get; set; }
    }
}
