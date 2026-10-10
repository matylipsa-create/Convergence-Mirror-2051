using System;
using System.Text.Json.Serialization;
using System.IO;

namespace ConquerOfDarkness;

public sealed class ConsumableItem
{
    [JsonPropertyName("id")]
    public string ItemId { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("health_restore")]
    public float HealthRestore { get; set; }

    [JsonPropertyName("sanity_restore")]
    public float SanityRestore { get; set; }

    [JsonPropertyName("panic_resistance_boost")]
    public float PanicResistanceBoost { get; set; }

    [JsonPropertyName("max_hp_buff_percentage")]
    public float MaxHpBuffPercentage { get; set; }

    [JsonPropertyName("hypothermia_resistance")]
    public float HypothermiaResistance { get; set; }

    [JsonPropertyName("passive_regen_rate_boost")]
    public float PassiveRegenRateBoost { get; set; }

    [JsonPropertyName("move_speed_boost")]
    public float MoveSpeedBoost { get; set; }

    [JsonPropertyName("hud_jitter_reduction")]
    public float HudJitterReduction { get; set; }

    [JsonPropertyName("phantom_clear_chance")]
    public float PhantomClearChance { get; set; }

    [JsonPropertyName("boost_duration_seconds")]
    public float BoostDurationSeconds { get; set; }

    [JsonPropertyName("buff_duration_minutes")]
    public float BuffDurationMinutes { get; set; }

    [JsonIgnore]
    public float EffectiveBuffDurationSeconds =>
        MathF.Max(BoostDurationSeconds, BuffDurationMinutes * 60.0f);

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ItemId) || string.IsNullOrWhiteSpace(Name) ||
            string.IsNullOrWhiteSpace(Category) ||
            !IsNonNegativeFinite(HealthRestore) ||
            !IsNonNegativeFinite(SanityRestore) ||
            !IsNormalized(PanicResistanceBoost) ||
            !IsNormalized(MaxHpBuffPercentage) ||
            !IsNormalized(HypothermiaResistance) ||
            !IsNonNegativeFinite(PassiveRegenRateBoost) ||
            !IsNonNegativeFinite(MoveSpeedBoost) ||
            !IsNormalized(HudJitterReduction) ||
            !IsNormalized(PhantomClearChance) ||
            !IsNonNegativeFinite(BoostDurationSeconds) ||
            !IsNonNegativeFinite(BuffDurationMinutes) ||
            (HasTimedEffect && EffectiveBuffDurationSeconds <= 0.0f))
        {
            throw new InvalidDataException($"Consumable '{ItemId}' has invalid properties.");
        }
    }

    private bool HasTimedEffect =>
        PanicResistanceBoost > 0.0f || MaxHpBuffPercentage > 0.0f ||
        HypothermiaResistance > 0.0f || PassiveRegenRateBoost > 0.0f ||
        MoveSpeedBoost > 0.0f || HudJitterReduction > 0.0f;

    private static bool IsNormalized(float value) =>
        float.IsFinite(value) && value is >= 0.0f and <= 1.0f;

    private static bool IsNonNegativeFinite(float value) =>
        float.IsFinite(value) && value >= 0.0f;
}
