using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Convergence.Binders;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace ConquerOfDarkness;

public enum MovementPause
{
    None,
    Short,
    Medium,
    Long
}

[Serializable]
public sealed class MovementProfile
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("speed")]
    public float Speed { get; set; }

    [JsonPropertyName("turnRate")]
    public float TurnRate { get; set; }

    [JsonPropertyName("aggression")]
    public int Aggression { get; set; }

    [JsonPropertyName("stability")]
    public int Stability { get; set; }

    [JsonPropertyName("circle")]
    public bool Circle { get; set; }

    [JsonPropertyName("groupBias")]
    public string GroupBias { get; set; } = "NONE";

    [JsonPropertyName("movementGlitch")]
    public bool MovementGlitch { get; set; }

    [JsonPropertyName("shockwaveStep")]
    public bool ShockwaveStep { get; set; }

    [JsonPropertyName("pause")]
    public MovementPause Pause { get; set; }

    [JsonPropertyName("speedRange")]
    public float[]? SpeedRange { get; set; }

    [JsonPropertyName("turnRateRange")]
    public float[]? TurnRateRange { get; set; }

    [JsonIgnore]
    public bool HasRandomSpeed => SpeedRange is { Length: 2 };

    [JsonIgnore]
    public bool HasRandomTurnRate => TurnRateRange is { Length: 2 };
}

public static class MovementProfileCatalog
{
    private const string CatalogPath = "res://Data/Enemies/movement_profiles.json";
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private static Dictionary<string, MovementProfile>? _profiles;

    public static MovementProfile Get(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
            throw new ArgumentException("Movement profile id cannot be empty.", nameof(profileId));

        if (_profiles is null)
            _profiles = LoadProfiles();

        if (!_profiles.TryGetValue(profileId, out MovementProfile? profile))
            throw new KeyNotFoundException($"Movement profile '{profileId}' is not defined.");

        return Clone(profile);
    }

    private static Dictionary<string, MovementProfile> LoadProfiles()
    {
        if (!GodotFileAccess.FileExists(CatalogPath))
            throw new FileNotFoundException($"Movement profile catalog not found: '{CatalogPath}'.");

        string json = GodotFileAccess.GetFileAsString(CatalogPath);
        if (!JsonSynapseAgent.TryValidateContentJson(json, out string error))
            throw new InvalidDataException($"Movement profile catalog '{CatalogPath}' is invalid: {error}.");
        MovementProfileDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<MovementProfileDocument>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Movement profile catalog '{CatalogPath}' is invalid.", exception);
        }

        if (document?.Profiles is null || document.Profiles.Count != 5)
            throw new InvalidDataException("Movement profile catalog must define exactly five profiles.");

        var profiles = new Dictionary<string, MovementProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (MovementProfile? profile in document.Profiles)
        {
            if (profile is null || string.IsNullOrWhiteSpace(profile.Id) ||
                !float.IsFinite(profile.Speed) || profile.Speed < 0.0f ||
                !float.IsFinite(profile.TurnRate) || profile.TurnRate < 0.0f ||
                profile.Aggression is < 1 or > 10 ||
                profile.Stability is < 1 or > 10 ||
                !ValidRange(profile.SpeedRange) || !ValidRange(profile.TurnRateRange))
            {
                throw new InvalidDataException("Movement profile has an invalid id, stat, or random range.");
            }

            if (!profiles.TryAdd(profile.Id, profile))
                throw new InvalidDataException($"Duplicate movement profile id '{profile.Id}'.");
        }

        return profiles;
    }

    private static bool ValidRange(float[]? range) =>
        range is null || (range.Length == 2 &&
            float.IsFinite(range[0]) && float.IsFinite(range[1]) &&
            range[0] > 0.0f && range[1] >= range[0]);

    private static MovementProfile Clone(MovementProfile source) => new()
    {
        Id = source.Id,
        Speed = source.Speed,
        TurnRate = source.TurnRate,
        Aggression = source.Aggression,
        Stability = source.Stability,
        Circle = source.Circle,
        GroupBias = source.GroupBias,
        MovementGlitch = source.MovementGlitch,
        ShockwaveStep = source.ShockwaveStep,
        Pause = source.Pause,
        SpeedRange = source.SpeedRange is null ? null : (float[])source.SpeedRange.Clone(),
        TurnRateRange = source.TurnRateRange is null ? null : (float[])source.TurnRateRange.Clone()
    };

    private sealed class MovementProfileDocument
    {
        [JsonPropertyName("profiles")]
        public List<MovementProfile>? Profiles { get; set; }
    }
}
