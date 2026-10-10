using System.Text.Json.Serialization;

namespace ConquerOfDarkness.Data.DTOs;

public sealed record BreachDirectorRulesDto
{
    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("imaginary_stability_threshold")]
    public float ImaginaryStabilityThreshold { get; init; }

    [JsonPropertyName("stable_stability_threshold")]
    public float StableStabilityThreshold { get; init; }

    [JsonPropertyName("low_stability_spawn_pressure")]
    public float LowStabilitySpawnPressure { get; init; }

    [JsonPropertyName("stable_spawn_pressure")]
    public float StableSpawnPressure { get; init; }

    [JsonPropertyName("maximum_screen_units")]
    public int MaximumScreenUnits { get; init; }

    [JsonPropertyName("maximum_bosses")]
    public int MaximumBosses { get; init; }

    [JsonPropertyName("maximum_elites")]
    public int MaximumElites { get; init; }

    [JsonPropertyName("minimum_nearby_horde_units")]
    public int MinimumNearbyHordeUnits { get; init; }

    [JsonPropertyName("maximum_nearby_horde_units")]
    public int MaximumNearbyHordeUnits { get; init; }
}
