using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace ConquerOfDarkness;

public sealed class AberrationCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly Dictionary<string, AberrationProfile> _profiles;

    private AberrationCatalog(Dictionary<string, AberrationProfile> profiles) =>
        _profiles = profiles;

    public IReadOnlyCollection<AberrationProfile> Profiles => _profiles.Values;

    public static AberrationCatalog Load(
        string path = "res://Data/Enemies/aberrations_database.json")
    {
        CatalogDocument? document = JsonDataLoader.Deserialize<CatalogDocument>(path, JsonOptions);
        if (document?.Aberrations is not { Count: > 0 } ||
            string.IsNullOrWhiteSpace(document.Version))
            throw new InvalidDataException($"Aberration catalog '{path}' has no aberrations.");

        var profiles = new Dictionary<string, AberrationProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (AberrationProfile? profile in document.Aberrations)
        {
            if (profile is null)
                throw new InvalidDataException("Aberration catalog contains a null profile.");

            profile.Validate();
            if (!profiles.TryAdd(profile.Id, profile))
                throw new InvalidDataException($"Aberration catalog contains duplicate id '{profile.Id}'.");
        }

        GD.Print($"[AberrationCatalog] Loaded {profiles.Count} aberration profiles.");
        return new AberrationCatalog(profiles);
    }

    public bool TryGet(string id, out AberrationProfile? profile)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Aberration id cannot be empty.", nameof(id));
        return _profiles.TryGetValue(id, out profile);
    }

    private sealed class CatalogDocument
    {
        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("aberrations")]
        public List<AberrationProfile>? Aberrations { get; set; }
    }
}

public sealed class AberrationProfile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("design_notes")]
    public string DesignNotes { get; set; } = string.Empty;

    [JsonPropertyName("dimensions")]
    public AberrationDimensions? Dimensions { get; set; }

    [JsonPropertyName("base_stats")]
    public AberrationBaseStats BaseStats { get; set; } = new();

    [JsonPropertyName("ai_behavior")]
    public AberrationAiBehavior AiBehavior { get; set; } = new();

    [JsonPropertyName("rendering")]
    public AberrationRendering Rendering { get; set; } = new();

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) ||
            string.IsNullOrWhiteSpace(Name) ||
            string.IsNullOrWhiteSpace(Category) ||
            BaseStats is null ||
            AiBehavior is null ||
            Rendering is null)
        {
            throw new InvalidDataException("Aberration identity, stats, AI, and rendering are required.");
        }

        BaseStats.Validate(Id);
        AiBehavior.Validate(Id);
        Rendering.Validate(Id);
        if (Dimensions is { WingspanMeters: var wingspan } &&
            (!float.IsFinite(wingspan) || wingspan <= 0.0f))
        {
            throw new InvalidDataException($"Aberration '{Id}' has an invalid wingspan.");
        }
    }
}

public sealed class AberrationBaseStats
{
    [JsonPropertyName("max_health")]
    public float MaxHealth { get; set; }

    [JsonPropertyName("movement_speed")]
    public float MovementSpeed { get; set; }

    [JsonPropertyName("base_damage")]
    public float BaseDamage { get; set; }

    [JsonPropertyName("quantum_resistance")]
    public float QuantumResistance { get; set; }

    internal void Validate(string id)
    {
        if (!float.IsFinite(MaxHealth) || MaxHealth <= 0.0f ||
            !float.IsFinite(MovementSpeed) || MovementSpeed <= 0.0f ||
            !float.IsFinite(BaseDamage) || BaseDamage < 0.0f ||
            !float.IsFinite(QuantumResistance) || QuantumResistance is < 0.0f or > 1.0f)
        {
            throw new InvalidDataException($"Aberration '{id}' has invalid base_stats.");
        }
    }
}

public sealed class AberrationAiBehavior
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("abilities")]
    public List<string> Abilities { get; set; } = new();

    [JsonPropertyName("target_priority")]
    public string TargetPriority { get; set; } = string.Empty;

    internal void Validate(string id)
    {
        if (string.IsNullOrWhiteSpace(Type) ||
            string.IsNullOrWhiteSpace(TargetPriority) ||
            Abilities is null ||
            Abilities.Exists(string.IsNullOrWhiteSpace))
        {
            throw new InvalidDataException($"Aberration '{id}' has invalid ai_behavior.");
        }
    }
}

public sealed class AberrationRendering
{
    [JsonPropertyName("shader_type")]
    public string ShaderType { get; set; } = string.Empty;

    [JsonPropertyName("mesh_node_density")]
    public float MeshNodeDensity { get; set; }

    [JsonPropertyName("emission_color_hex")]
    public string EmissionColorHex { get; set; } = string.Empty;

    [JsonPropertyName("wireframe_jitter_intensity")]
    public float WireframeJitterIntensity { get; set; }

    [JsonPropertyName("phantom_ghosts_enabled")]
    public bool PhantomGhostsEnabled { get; set; }

    internal void Validate(string id)
    {
        if (string.IsNullOrWhiteSpace(ShaderType) ||
            !float.IsFinite(MeshNodeDensity) || MeshNodeDensity <= 0.0f ||
            !IsHexColor(EmissionColorHex) ||
            !float.IsFinite(WireframeJitterIntensity) ||
            WireframeJitterIntensity is < 0.0f or > 1.0f)
        {
            throw new InvalidDataException($"Aberration '{id}' has invalid rendering settings.");
        }
    }

    public Color GetEmissionColor()
    {
        uint rgb = uint.Parse(
            EmissionColorHex.AsSpan(1),
            System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture);
        return new Color(
            ((rgb >> 16) & 0xFF) / 255.0f,
            ((rgb >> 8) & 0xFF) / 255.0f,
            (rgb & 0xFF) / 255.0f);
    }

    private static bool IsHexColor(string value) =>
        value.Length == 7 && value[0] == '#' &&
        uint.TryParse(value.AsSpan(1), System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture, out _);
}

public sealed class AberrationDimensions
{
    [JsonPropertyName("wingspan_meters")]
    public float WingspanMeters { get; set; }
}

internal static class JsonDataLoader
{
    private static readonly JsonSerializerOptions CommonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static T? Deserialize<T>(string path, JsonSerializerOptions? options = null)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("JSON data path cannot be empty.", nameof(path));
        if (!GodotFileAccess.FileExists(path))
            throw new FileNotFoundException($"JSON data file was not found: '{path}'.");

        try
        {
            return JsonSerializer.Deserialize<T>(
                GodotFileAccess.GetFileAsString(path),
                options ?? CommonOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"JSON data file '{path}' is malformed.", exception);
        }
    }
}
