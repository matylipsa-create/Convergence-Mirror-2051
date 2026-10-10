using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ConquerOfDarkness;

[Serializable]
public sealed class DnaProfile
{
    [JsonPropertyName("radiation_resistance")]
    public float RadiationResistance { get; init; }

    [JsonPropertyName("quantum_stability")]
    public float QuantumStability { get; init; } = 1.0f;

    [JsonPropertyName("synaptic_degeneration_risk")]
    public float SynapticDegenerationRisk { get; init; }

    [JsonPropertyName("biases")]
    public List<string> Biases { get; init; } = new();

    [JsonIgnore]
    public float VisualInstabilityFactor =>
        Math.Clamp((1.0f - QuantumStability) + SynapticDegenerationRisk, 0.0f, 1.0f);

    public void Validate()
    {
        if (!IsNormalized(RadiationResistance) ||
            !IsNormalized(QuantumStability) ||
            !IsNormalized(SynapticDegenerationRisk))
        {
            throw new ArgumentOutOfRangeException(
                nameof(DnaProfile),
                "DNA profile resistances, stability, and degeneration risk must be between 0 and 1.");
        }

        if (Biases is null || Biases.Exists(string.IsNullOrWhiteSpace))
            throw new ArgumentException("DNA bias names cannot be empty.", nameof(Biases));
    }

    private static bool IsNormalized(float value) =>
        float.IsFinite(value) && value is >= 0.0f and <= 1.0f;
}
