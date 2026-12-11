using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Convergence.Binders;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class ProceduralEnemyVisualBinder : Node3D
{
    private const string BlueprintPath = "res://Data/Enemies/enemy_blueprints.json";
    private static readonly Lazy<EnemyBlueprintDocument> BlueprintCatalog = new(LoadBlueprints);

    private string _archetype = "horde";
    private Color? _primaryColor;
    private bool _rebuildQueued;

    [Export]
    public ShaderMaterial? ToonMaterial { get; set; }

    [Export]
    public string Archetype
    {
        get => _archetype;
        set
        {
            _archetype = value;
            if (IsInsideTree())
                ScheduleRebuild();
        }
    }

    public override void _Ready() => ScheduleRebuild();

    public void Configure(EnemyData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        _archetype = ResolveArchetype(data);
        _primaryColor = TryParseHexColor(data.Blood, out Color color) ? color : null;
        if (IsInsideTree())
            ScheduleRebuild();
    }

    private void ScheduleRebuild()
    {
        if (_rebuildQueued)
            return;

        _rebuildQueued = true;
        Callable.From(Rebuild).CallDeferred();
    }

    private void Rebuild()
    {
        _rebuildQueued = false;
        if (ToonMaterial is null)
            throw new InvalidOperationException("Procedural enemy visuals require a Toon material.");

        EnemyBlueprintDocument catalog = BlueprintCatalog.Value;
        if (!catalog.Archetypes.TryGetValue(_archetype, out EnemyBlueprint? blueprint) ||
            blueprint?.Parts is null || blueprint.Parts.Count == 0)
        {
            throw new InvalidDataException(
                $"Enemy blueprint archetype '{_archetype}' is missing or empty in '{BlueprintPath}'.");
        }

        foreach (Node child in GetChildren())
        {
            RemoveChild(child);
            child.Free();
        }

        foreach (EnemyBlueprintPart part in blueprint.Parts)
        {
            Mesh mesh = CreateMesh(part);
            Color partColor = part.Primary && _primaryColor.HasValue
                ? _primaryColor.Value
                : ResolvePaletteColor(catalog, part.Color);
            var instance = new MeshInstance3D
            {
                Name = part.Id,
                Mesh = mesh,
                Position = ToVector3(part.Position, $"{part.Id}.position"),
                MaterialOverride = CreateMaterial(partColor, part.Emissive)
            };
            AddChild(instance);
        }
    }

    private ShaderMaterial CreateMaterial(Color color, bool emissive)
    {
        ShaderMaterial material = ToonMaterial!.Duplicate() as ShaderMaterial
            ?? throw new InvalidOperationException("Could not duplicate the enemy Toon material.");
        material.ResourceLocalToScene = true;
        material.SetShaderParameter("albedo_color", color);
        if (emissive)
        {
            material.SetShaderParameter("emission_color", color);
            material.SetShaderParameter("emission_energy", 0.9f);
        }
        return material;
    }

    private static Mesh CreateMesh(EnemyBlueprintPart part)
    {
        Vector3 size = ToVector3(part.Size, $"{part.Id}.size");
        if (size.X <= 0.0f || size.Y <= 0.0f || size.Z <= 0.0f)
            throw new InvalidDataException($"Enemy blueprint part '{part.Id}' has non-positive dimensions.");

        return part.Shape.ToLowerInvariant() switch
        {
            "box" => new BoxMesh { Size = size },
            "sphere" => CreateSphereMesh(size),
            "capsule" => new CapsuleMesh { Radius = Mathf.Min(size.X, size.Z) * 0.5f, Height = size.Y },
            "cylinder" => new CylinderMesh { TopRadius = size.X * 0.5f, BottomRadius = size.X * 0.5f, Height = size.Y },
            _ => throw new InvalidDataException(
                $"Enemy blueprint part '{part.Id}' uses unsupported shape '{part.Shape}'.")
        };
    }

    private static SphereMesh CreateSphereMesh(Vector3 size)
    {
        float diameter = Mathf.Max(size.X, Mathf.Max(size.Y, size.Z));
        return new SphereMesh { Radius = diameter * 0.5f, Height = diameter };
    }

    private static EnemyBlueprintDocument LoadBlueprints()
    {
        if (!GodotFileAccess.FileExists(BlueprintPath))
            throw new FileNotFoundException($"Enemy blueprints were not found: '{BlueprintPath}'.");

        string json = GodotFileAccess.GetFileAsString(BlueprintPath);
        if (!JsonSynapseAgent.TryValidateContentJson(json, out string error))
            throw new InvalidDataException($"Enemy blueprints '{BlueprintPath}' are invalid: {error}.");

        try
        {
            EnemyBlueprintDocument? document = JsonSerializer.Deserialize<EnemyBlueprintDocument>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (document is null ||
                document.SchemaVersion != 1 ||
                document.Archetypes is null ||
                document.Archetypes.Count == 0 ||
                document.Palette is null ||
                document.Palette.Count == 0)
                throw new InvalidDataException($"Enemy blueprints '{BlueprintPath}' have no archetypes or palette.");
            return document;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Enemy blueprints '{BlueprintPath}' contain invalid JSON.", exception);
        }
    }

    private static Color ResolvePaletteColor(EnemyBlueprintDocument catalog, string colorName)
    {
        if (!catalog.Palette.TryGetValue(colorName, out string? hex) ||
            !TryParseHexColor(hex, out Color color))
        {
            throw new InvalidDataException(
                $"Enemy blueprint palette entry '{colorName}' is missing or invalid.");
        }
        return color;
    }

    private static string ResolveArchetype(EnemyData data)
    {
        if (data.Id.Contains("colossus", StringComparison.OrdinalIgnoreCase) ||
            data.Health >= 1000 ||
            string.Equals(data.MovementProfile, "COLOSSAL", StringComparison.OrdinalIgnoreCase))
        {
            return "colossus";
        }

        return string.Equals(data.Role, "elite", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(data.Role, "heavy", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(data.Role, "guard", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(data.Role, "controller", StringComparison.OrdinalIgnoreCase)
            ? "elite"
            : "horde";
    }

    private static Vector3 ToVector3(float[]? values, string field)
    {
        if (values is not { Length: 3 } ||
            !float.IsFinite(values[0]) ||
            !float.IsFinite(values[1]) ||
            !float.IsFinite(values[2]))
        {
            throw new InvalidDataException($"Enemy blueprint field '{field}' must contain three finite numbers.");
        }
        return new Vector3(values[0], values[1], values[2]);
    }

    private static bool TryParseHexColor(string? value, out Color color)
    {
        color = Colors.White;
        if (value is null || value.Length != 7 || value[0] != '#')
            return false;
        if (!byte.TryParse(value.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out byte red) ||
            !byte.TryParse(value.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out byte green) ||
            !byte.TryParse(value.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out byte blue))
            return false;

        color = new Color(red / 255.0f, green / 255.0f, blue / 255.0f);
        return true;
    }

    private sealed class EnemyBlueprintDocument
    {
        public EnemyBlueprintDocument()
        {
        }

        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; }

        [JsonPropertyName("palette")]
        public Dictionary<string, string> Palette { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        [JsonPropertyName("archetypes")]
        public Dictionary<string, EnemyBlueprint> Archetypes { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class EnemyBlueprint
    {
        public EnemyBlueprint()
        {
        }

        [JsonPropertyName("parts")]
        public List<EnemyBlueprintPart> Parts { get; set; } = new();
    }

    private sealed class EnemyBlueprintPart
    {
        public EnemyBlueprintPart()
        {
        }

        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("shape")]
        public string Shape { get; set; } = string.Empty;

        [JsonPropertyName("size")]
        public float[] Size { get; set; } = Array.Empty<float>();

        [JsonPropertyName("position")]
        public float[] Position { get; set; } = Array.Empty<float>();

        [JsonPropertyName("color")]
        public string Color { get; set; } = string.Empty;

        [JsonPropertyName("primary")]
        public bool Primary { get; set; }

        [JsonPropertyName("emissive")]
        public bool Emissive { get; set; }
    }
}
