using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using ConquerOfDarkness.Equipment;

namespace ConquerOfDarkness.Data;

public enum MutagenType
{
    BiologicalPilotMirror,
    AegisAiOverclock,
    NightmareMutagen,
    BreedersMutagen,
    ReaperMutagen,
    ReversoMutagen,
    OmniosMutagen
}

public sealed class PlayerProgressData
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public int RunCount { get; set; }
    public int SystemGlitchLevel { get; set; }
    public int BreachesContained { get; set; }
    public int JinetesDefeated { get; set; }
    public float TotalKarma { get; set; }
    public MutagenType MutagenType { get; set; } = MutagenType.BiologicalPilotMirror;
    public MutagenType CoreMutagenProfile { get; set; } = MutagenType.BiologicalPilotMirror;
    public AegisArchetype AegisArchetype { get; set; } = AegisArchetype.Exodia;
    public List<string> UnlockedAegisModules { get; set; } = new();
    public Dictionary<AegisCustomizationSlot, string> EquippedAegisPieces { get; set; } = new();
    public Dictionary<string, int> ParadoxEchoes { get; set; } = new(StringComparer.Ordinal);

    public string Serialize()
    {
        Validate();
        return JsonSerializer.Serialize(this, JsonOptions);
    }

    public static DeserializationResult<PlayerProgressData> TryDeserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return DeserializationResult<PlayerProgressData>.Fail("Progress JSON cannot be empty.");
        }

        try
        {
            PlayerProgressData? progress = JsonSerializer.Deserialize<PlayerProgressData>(json, JsonOptions);
            if (progress is null)
            {
                return DeserializationResult<PlayerProgressData>.Fail(
                    "Progress JSON did not contain a player progress object.");
            }

            if (!HasProperty(json, nameof(CoreMutagenProfile)))
                progress.CoreMutagenProfile = progress.MutagenType;

            progress.Validate();
            return DeserializationResult<PlayerProgressData>.Ok(progress);
        }
        catch (JsonException exception)
        {
            return DeserializationResult<PlayerProgressData>.Fail($"Malformed progress JSON: {exception.Message}");
        }
        catch (ArgumentException exception)
        {
            return DeserializationResult<PlayerProgressData>.Fail($"Invalid progress data: {exception.Message}");
        }
        catch (NotSupportedException exception)
        {
            return DeserializationResult<PlayerProgressData>.Fail(
                $"Unsupported progress JSON: {exception.Message}");
        }
    }

    [Obsolete("Use TryDeserialize for explicit error handling.")]
    public static PlayerProgressData Deserialize(string json)
    {
        DeserializationResult<PlayerProgressData> result = TryDeserialize(json);
        return result.Success && result.Data is not null ? result.Data : new PlayerProgressData();
    }

    public void Validate()
    {
        if (RunCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RunCount), "Run count cannot be negative.");
        }

        if (BreachesContained < 0)
            throw new ArgumentOutOfRangeException(nameof(BreachesContained), "Contained breach count cannot be negative.");
        if (JinetesDefeated < 0)
            throw new ArgumentOutOfRangeException(nameof(JinetesDefeated), "Defeated Jinete count cannot be negative.");
        if (!float.IsFinite(TotalKarma))
            throw new ArgumentOutOfRangeException(nameof(TotalKarma), "Total karma must be finite.");

        if (SystemGlitchLevel is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(SystemGlitchLevel),
                "System glitch level must be between 0 and 100.");
        }

        if (!Enum.IsDefined(MutagenType))
        {
            throw new ArgumentOutOfRangeException(nameof(MutagenType), "Mutagen type is not recognized.");
        }

        if (!Enum.IsDefined(CoreMutagenProfile))
        {
            throw new ArgumentOutOfRangeException(
                nameof(CoreMutagenProfile),
                "Core mutagen profile is not recognized.");
        }

        if (!Enum.IsDefined(AegisArchetype))
        {
            throw new ArgumentOutOfRangeException(nameof(AegisArchetype), "A.E.G.I.S. archetype is not recognized.");
        }

        if (UnlockedAegisModules is null || EquippedAegisPieces is null)
        {
            throw new ArgumentException("A.E.G.I.S. loadout data cannot be null.");
        }

        var uniqueModules = new HashSet<string>(StringComparer.Ordinal);
        foreach (string? module in UnlockedAegisModules)
        {
            if (string.IsNullOrWhiteSpace(module) || !uniqueModules.Add(module))
            {
                throw new ArgumentException(
                    "Unlocked Aegis module identifiers must be unique and non-empty.",
                    nameof(UnlockedAegisModules));
            }
        }

        foreach (KeyValuePair<AegisCustomizationSlot, string> piece in EquippedAegisPieces)
        {
            if (!Enum.IsDefined(piece.Key) || string.IsNullOrWhiteSpace(piece.Value))
            {
                throw new ArgumentException(
                    "Equipped A.E.G.I.S. pieces must have valid slots and non-empty identifiers.",
                    nameof(EquippedAegisPieces));
            }
        }

        if (ParadoxEchoes is null)
        {
            throw new ArgumentException("Paradox echoes cannot be null.", nameof(ParadoxEchoes));
        }

        foreach (KeyValuePair<string, int> echo in ParadoxEchoes)
        {
            if (string.IsNullOrWhiteSpace(echo.Key) || echo.Value < 0)
            {
                throw new ArgumentException(
                    "Paradox echo regions must be non-empty and counts cannot be negative.",
                    nameof(ParadoxEchoes));
            }
        }
    }

    private static bool HasProperty(string json, string propertyName)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

}

public readonly struct DeserializationResult<T>
{
    private DeserializationResult(bool success, T? data, string? errorMessage)
    {
        Success = success;
        Data = data;
        ErrorMessage = errorMessage;
    }

    public bool Success { get; }
    public T? Data { get; }
    public string? ErrorMessage { get; }

    public static DeserializationResult<T> Ok(T data) => new(true, data, null);
    public static DeserializationResult<T> Fail(string error) => new(false, default, error);
}
