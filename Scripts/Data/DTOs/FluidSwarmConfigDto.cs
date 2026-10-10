using System.Text.Json.Serialization;

namespace ConquerOfDarkness.Data.DTOs;

public sealed record FluidSwarmConfigDto
{
    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("cohesion_speed")]
    public float CohesionSpeed { get; init; }

    [JsonPropertyName("explosion_dispersion")]
    public float ExplosionDispersion { get; init; }

    [JsonPropertyName("recohere_delay_seconds")]
    public float RecohereDelaySeconds { get; init; }

    [JsonPropertyName("lod_distance_meters")]
    public float LodDistanceMeters { get; init; }

    [JsonPropertyName("far_lod_density_multiplier")]
    public float FarLodDensityMultiplier { get; init; }

    [JsonPropertyName("maximum_render_distance_meters")]
    public float MaximumRenderDistanceMeters { get; init; }
}
