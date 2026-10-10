using System.Text.Json.Serialization;

namespace ConquerOfDarkness.Data.DTOs;

public sealed record BreachAnomalyEffectsDto
{
    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("gravitational_lens_radius")]
    public float GravitationalLensRadius { get; init; }

    [JsonPropertyName("gravitational_lens_strength")]
    public float GravitationalLensStrength { get; init; }

    [JsonPropertyName("projectile_curvature_strength")]
    public float ProjectileCurvatureStrength { get; init; }

    [JsonPropertyName("spectrum_detection_range")]
    public float SpectrumDetectionRange { get; init; }

    [JsonPropertyName("spectrum_stability_drain_per_second")]
    public float SpectrumStabilityDrainPerSecond { get; init; }

    [JsonPropertyName("refresh_interval_seconds")]
    public float RefreshIntervalSeconds { get; init; }
}
