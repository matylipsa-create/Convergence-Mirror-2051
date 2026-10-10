using System;
using System.IO;
using System.Text.Json.Serialization;

namespace ConquerOfDarkness;

public sealed class EquipmentItem
{
    private bool _stfTriggerArmed = true;

    [JsonPropertyName("id")]
    public string ItemId { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("ballistic_protection")]
    public float BallisticProtection { get; set; }

    [JsonPropertyName("slash_protection")]
    public float SlashProtection { get; set; }

    [JsonPropertyName("quantum_resistance")]
    public float QuantumResistance { get; set; }

    [JsonPropertyName("stf_solidification_threshold")]
    public float StfSolidificationThreshold { get; set; }

    [JsonPropertyName("stf_damage_mitigation")]
    public float StfDamageMitigation { get; set; }

    [JsonPropertyName("stf_duration_seconds")]
    public float StfDurationSeconds { get; set; }

    [JsonPropertyName("sonic_immunity")]
    public bool SonicImmunity { get; set; }

    [JsonPropertyName("impact_protection")]
    public float ImpactProtection { get; set; }

    [JsonPropertyName("movement_speed_multiplier")]
    public float MovementSpeedMultiplier { get; set; } = 1.0f;

    [JsonPropertyName("horde_knockback_immunity")]
    public bool HordeKnockbackImmunity { get; set; }

    [JsonIgnore]
    public float StfRemainingSeconds { get; private set; }

    [JsonIgnore]
    public bool IsStfSolidified => StfRemainingSeconds > 0.0f;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ItemId) || string.IsNullOrWhiteSpace(Name) ||
            !IsNormalized(BallisticProtection) ||
            !IsNormalized(SlashProtection) ||
            !IsNormalized(QuantumResistance) ||
            !IsNormalized(StfSolidificationThreshold) ||
            !IsNormalized(StfDamageMitigation) ||
            !IsNormalized(ImpactProtection) ||
            !float.IsFinite(MovementSpeedMultiplier) ||
            MovementSpeedMultiplier is <= 0.0f or > 1.0f ||
            !float.IsFinite(StfDurationSeconds) || StfDurationSeconds < 0.0f ||
            ((StfSolidificationThreshold > 0.0f || StfDamageMitigation > 0.0f) &&
             StfDurationSeconds <= 0.0f))
        {
            throw new InvalidDataException($"Equipment '{ItemId}' has invalid properties.");
        }
    }

    public EquipmentItem CreateRuntimeInstance() => new()
    {
        ItemId = ItemId,
        Name = Name,
        BallisticProtection = BallisticProtection,
        SlashProtection = SlashProtection,
        QuantumResistance = QuantumResistance,
        StfSolidificationThreshold = StfSolidificationThreshold,
        StfDamageMitigation = StfDamageMitigation,
        StfDurationSeconds = StfDurationSeconds,
        SonicImmunity = SonicImmunity,
        ImpactProtection = ImpactProtection,
        MovementSpeedMultiplier = MovementSpeedMultiplier,
        HordeKnockbackImmunity = HordeKnockbackImmunity
    };

    public void AdvanceTime(float deltaSeconds)
    {
        if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
        StfRemainingSeconds = MathF.Max(0.0f, StfRemainingSeconds - deltaSeconds);
    }

    internal bool TryActivateStf(float currentHealth, float maximumHealth, float projectedHealth)
    {
        if (StfSolidificationThreshold <= 0.0f || StfRemainingSeconds > 0.0f)
            return false;

        float thresholdHealth = maximumHealth * StfSolidificationThreshold;
        if (currentHealth > thresholdHealth)
            _stfTriggerArmed = true;
        if (!_stfTriggerArmed || projectedHealth > thresholdHealth)
            return false;

        _stfTriggerArmed = false;
        StfRemainingSeconds = StfDurationSeconds;
        return true;
    }

    private static bool IsNormalized(float value) =>
        float.IsFinite(value) && value is >= 0.0f and <= 1.0f;
}
