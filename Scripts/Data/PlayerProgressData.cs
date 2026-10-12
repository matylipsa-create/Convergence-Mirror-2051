using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ConquerOfDarkness.Data;

public enum MutagenType
{
    BiologicalPilotMirror,
    AegisAiOverclock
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
    public MutagenType MutagenType { get; set; } = MutagenType.BiologicalPilotMirror;
    public List<string> UnlockedAegisModules { get; set; } = new();
    public Dictionary<string, int> ParadoxEchoes { get; set; } = new(StringComparer.Ordinal);

    public string Serialize()
    {
        Validate();
        return JsonSerializer.Serialize(this, JsonOptions);
    }

    public static PlayerProgressData Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new ArgumentException("Progress JSON cannot be empty.", nameof(json));
        }

        PlayerProgressData progress = JsonSerializer.Deserialize<PlayerProgressData>(json, JsonOptions)
            ?? throw new JsonException("Progress JSON did not contain a player progress object.");
        progress.Validate();
        return progress;
    }

    public void Validate()
    {
        if (RunCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RunCount), "Run count cannot be negative.");
        }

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

        if (UnlockedAegisModules is null)
        {
            throw new ArgumentException("Unlocked Aegis modules cannot be null.", nameof(UnlockedAegisModules));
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
}
