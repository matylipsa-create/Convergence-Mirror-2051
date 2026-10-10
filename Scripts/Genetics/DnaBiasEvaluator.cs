using System;
using Godot;

namespace ConquerOfDarkness;

public static class DnaBiasEvaluator
{
    private const float SpontaneousMutationHealthLoss = 0.15f;
    private const float SpontaneousMutationMaximumJitter = 0.5f;
    private const float StabilityThreshold = 0.30f;

    public static void ApplyBiases(OperatorStats stats, DnaProfile dna)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(dna);
        dna.Validate();
        ValidateStats(stats);

        stats.RadiationResistance = Mathf.Clamp(
            stats.RadiationResistance + dna.RadiationResistance, 0.0f, 1.0f);

        foreach (string bias in dna.Biases)
        {
            switch (bias)
            {
                case "Hyper-Adrenocortical":
                    stats.MovementSpeed *= 1.20f;
                    stats.AdrenalineRechargeRate *= 1.15f;
                    stats.MentalTraumaResistance *= 0.90f;
                    LogApplied(bias);
                    break;

                case "CERN Pulse Immunity":
                    stats.QuantumDamageResistance = Mathf.Clamp(
                        stats.QuantumDamageResistance + 0.50f, 0.0f, 1.0f);
                    stats.BreachDamageResistance = Mathf.Clamp(
                        stats.BreachDamageResistance + 0.50f, 0.0f, 1.0f);
                    LogApplied(bias);
                    break;

                case "Dissociative Propensity":
                    stats.ImaginaryTransitionRate *= 1.35f;
                    if (stats.IsFractured)
                        stats.CriticalChanceWhenFractured += 0.25f;
                    LogApplied(bias);
                    break;

                case "Mitochondrial Optimization":
                    stats.MaxHealth *= 1.30f;
                    stats.PassiveRegenerationPerSecond =
                        MathF.Max(stats.PassiveRegenerationPerSecond, stats.MaxHealth * 0.01f);
                    LogApplied(bias);
                    break;

                case "CRISPR-V Augmented":
                    stats.IsBiologicalToxinImmune = true;
                    stats.CraftingSpeed *= 1.10f;
                    LogApplied(bias);
                    break;

                case "Spontaneous Cell Mutation":
                    ApplySpontaneousMutation(stats);
                    LogApplied(bias);
                    break;

                case "Organic Heavy Metal Tolerance":
                    stats.IsRadiationPoisoningImmuneInTerrestrialRuins = true;
                    LogApplied(bias);
                    break;

                default:
                    GD.Print($"[DnaBiasEvaluator] Unrecognized or neutral bias: {bias}");
                    break;
            }
        }

        stats.VisualInstabilityFactor = CalculateVisualInstabilityFactor(
            dna,
            stats.VisualJitterFactor);
    }

    public static float CalculateVisualInstabilityFactor(
        DnaProfile dna,
        float additionalJitter = 0.0f)
    {
        ArgumentNullException.ThrowIfNull(dna);
        dna.Validate();
        if (!float.IsFinite(additionalJitter) || additionalJitter < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(additionalJitter));

        return Mathf.Clamp(
            (1.0f - dna.QuantumStability) +
            dna.SynapticDegenerationRisk +
            additionalJitter,
            0.0f,
            1.0f);
    }

    private static void ApplySpontaneousMutation(OperatorStats stats)
    {
        if (stats.CurrentMentalStability >= StabilityThreshold)
            return;

        float instability = 1.0f - stats.CurrentMentalStability / StabilityThreshold;
        stats.MaxHealth *= 1.0f - SpontaneousMutationHealthLoss * instability;
        stats.VisualJitterFactor += SpontaneousMutationMaximumJitter * instability;
    }

    private static void ValidateStats(OperatorStats stats)
    {
        if (!float.IsFinite(stats.MaxHealth) || stats.MaxHealth <= 0.0f ||
            !float.IsFinite(stats.MovementSpeed) || stats.MovementSpeed < 0.0f ||
            !IsNonNegativeFinite(stats.AdrenalineRechargeRate) ||
            !IsNormalized(stats.MentalTraumaResistance) ||
            !IsNormalized(stats.QuantumDamageResistance) ||
            !IsNormalized(stats.BreachDamageResistance) ||
            !IsNonNegativeFinite(stats.ImaginaryTransitionRate) ||
            !IsNonNegativeFinite(stats.CriticalChanceWhenFractured) ||
            !IsNonNegativeFinite(stats.PassiveRegenerationPerSecond) ||
            !IsNonNegativeFinite(stats.CraftingSpeed) ||
            !IsNormalized(stats.RadiationResistance) ||
            !IsNonNegativeFinite(stats.VisualJitterFactor) ||
            !float.IsFinite(stats.CurrentMentalStability) ||
            stats.CurrentMentalStability is < 0.0f or > 1.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(stats),
                "Operator health, speed, and mental stability contain invalid values.");
        }
    }

    private static bool IsNormalized(float value) =>
        float.IsFinite(value) && value is >= 0.0f and <= 1.0f;

    private static bool IsNonNegativeFinite(float value) =>
        float.IsFinite(value) && value >= 0.0f;

    private static void LogApplied(string bias) =>
        GD.Print($"[DnaBiasEvaluator] Applied bias: {bias}");
}
