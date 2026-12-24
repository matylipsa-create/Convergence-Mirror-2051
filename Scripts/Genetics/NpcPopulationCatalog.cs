using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace ConquerOfDarkness;

public sealed class NpcPopulationCatalog
{
    private const string DefaultPath = "res://Data/NPCs/npc_population_database.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
    private static readonly ConcurrentDictionary<string, byte> LoggedCatalogPaths =
        new(StringComparer.Ordinal);

    private readonly Dictionary<string, NpcPopulationProfile> _profiles;

    private NpcPopulationCatalog(Dictionary<string, NpcPopulationProfile> profiles) =>
        _profiles = profiles;

    public IReadOnlyCollection<NpcPopulationProfile> Profiles => _profiles.Values;

    public static NpcPopulationCatalog LoadDefault() => Load(DefaultPath);

    public static NpcPopulationCatalog Load(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Population catalog path cannot be empty.", nameof(path));
        if (!GodotFileAccess.FileExists(path))
            throw new FileNotFoundException($"Population catalog was not found: '{path}'.");

        PopulationDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<PopulationDocument>(
                GodotFileAccess.GetFileAsString(path),
                JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Population catalog '{path}' contains invalid JSON.", exception);
        }

        List<NpcPopulationProfile>? entries = document?.Entities ?? document?.NpcTypes;
        if (entries is null || entries.Count == 0)
            throw new InvalidDataException($"Population catalog '{path}' has no population entries.");
        if (document?.Entities is not null && string.IsNullOrWhiteSpace(document.Version))
            throw new InvalidDataException($"Population catalog '{path}' has no version.");

        var profiles = new Dictionary<string, NpcPopulationProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (NpcPopulationProfile? profile in entries)
        {
            if (profile is null)
                throw new InvalidDataException("Population catalog contains a null profile.");

            profile.NormalizeLegacyFields();
            if (string.IsNullOrWhiteSpace(profile.Id) ||
                string.IsNullOrWhiteSpace(profile.Name) ||
                string.IsNullOrWhiteSpace(profile.Role))
            {
                throw new InvalidDataException(
                    "Every population entry must have a non-empty id, name, and role.");
            }

            profile.DnaProfile?.Validate();
            profile.MentalState?.Validate(profile.Id);
            profile.RenderingParams?.Validate(profile.Id);
            if (!profiles.TryAdd(profile.Id, profile))
                throw new InvalidDataException($"Population catalog contains duplicate id '{profile.Id}'.");
        }

        if (LoggedCatalogPaths.TryAdd(path, 0))
            GD.Print($"[NpcPopulationCatalog] Loaded {profiles.Count} population profiles from '{path}'.");
        return new NpcPopulationCatalog(profiles);
    }

    public bool TryGetProfile(string id, out NpcPopulationProfile? profile)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Population profile id cannot be empty.", nameof(id));

        return _profiles.TryGetValue(id, out profile);
    }

    public bool TryApplyDnaBiases(string id, OperatorStats stats)
    {
        ArgumentNullException.ThrowIfNull(stats);
        if (!TryGetProfile(id, out NpcPopulationProfile? profile) ||
            profile?.DnaProfile is not { } dnaProfile)
        {
            return false;
        }

        DnaBiasEvaluator.ApplyBiases(stats, dnaProfile);
        return true;
    }

    private sealed class PopulationDocument
    {
        [JsonPropertyName("npcTypes")]
        public List<NpcPopulationProfile>? NpcTypes { get; set; }

        [JsonPropertyName("entities")]
        public List<NpcPopulationProfile>? Entities { get; set; }

        [JsonPropertyName("version")]
        public string? Version { get; set; }
    }
}

public sealed class NpcPopulationProfile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("full_name")]
    public string? FullName { get; set; }

    [JsonPropertyName("aka")]
    public string? Aka { get; set; }

    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;

    [JsonPropertyName("job")]
    public string? Job { get; set; }

    [JsonPropertyName("assignment")]
    public string? Assignment { get; set; }

    [JsonPropertyName("dna_profile")]
    public DnaProfile? DnaProfile { get; set; }

    [JsonPropertyName("dnaProfile")]
    public DnaProfile? LegacyDnaProfile
    {
        get => null;
        set => DnaProfile ??= value;
    }

    [JsonPropertyName("mental_state")]
    public PopulationMentalState? MentalState { get; set; }

    [JsonPropertyName("rendering_params")]
    public PopulationRenderingParams? RenderingParams { get; set; }

    public void NormalizeLegacyFields()
    {
        Name = string.IsNullOrWhiteSpace(FullName) ? Name : FullName;
        Role = string.IsNullOrWhiteSpace(Job) ? Role : Job;
    }
}

public sealed class PopulationMentalState
{
    [JsonPropertyName("current_stability")]
    public float CurrentStability { get; set; }

    [JsonPropertyName("threshold_mode")]
    public string ThresholdMode { get; set; } = string.Empty;

    [JsonIgnore]
    public float NormalizedStability => CurrentStability / 100.0f;

    public void Validate(string profileId)
    {
        if (!float.IsFinite(CurrentStability) || CurrentStability is < 0.0f or > 100.0f ||
            string.IsNullOrWhiteSpace(ThresholdMode))
        {
            throw new InvalidDataException(
                $"Population profile '{profileId}' has an invalid mental_state.");
        }
    }
}

public sealed class PopulationRenderingParams
{
    [JsonPropertyName("emission_color_hex")]
    public string EmissionColorHex { get; set; } = string.Empty;

    [JsonPropertyName("wireframe_jitter_intensity")]
    public float WireframeJitterIntensity { get; set; }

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

    public void Validate(string profileId)
    {
        if (string.IsNullOrEmpty(EmissionColorHex) ||
            EmissionColorHex.Length != 7 ||
            EmissionColorHex[0] != '#' ||
            !uint.TryParse(EmissionColorHex.AsSpan(1), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out _) ||
            !float.IsFinite(WireframeJitterIntensity) ||
            WireframeJitterIntensity is < 0.0f or > 1.0f)
        {
            throw new InvalidDataException(
                $"Population profile '{profileId}' has invalid rendering_params.");
        }
    }
}
