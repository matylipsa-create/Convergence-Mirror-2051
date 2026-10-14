using System;
using Godot;

namespace ConquerOfDarkness;

public static class CombatDamageTypes
{
    public const string Physical = "Physical";
    public const string Impact = "Impact";
    public const string Slash = "Slash";
    public const string Quantum = "Quantum";
    public const string Breach = "Breach";
    public const string SonicSanityDrain = "Sonic_Sanity_Drain";
    public const string Mental = "Mental";
    public const string Panic = "Panic";
    public const string Hypothermia = "Hypothermia";
}

public static class CombatMitigationEngine
{
    public const string ParanoiaCriticalGambitId = "Carga Crítica de Paranoia";
    private const float ImaginaryNumberThreshold = 0.40f;
    private const float ImaginaryNumberDamageMultiplier = 1.25f;
    private const float ParanoiaCriticalChanceBonus = 0.25f;

    internal static void ValidateDamageType(string damageType)
    {
        if (string.IsNullOrWhiteSpace(damageType))
            throw new ArgumentException("Damage type cannot be empty.", nameof(damageType));
        if (!IsSupportedDamageType(damageType))
        {
            throw new ArgumentOutOfRangeException(
                nameof(damageType), damageType, "Unsupported combat damage type.");
        }
    }

    public static float CalculateFinalDamage(
        float baseDamage,
        string damageType,
        OperatorStats stats,
        EquipmentItem? armor,
        ConsumableBuffs activeBuffs,
        float currentMentalStability) =>
        CalculateFinalDamage(baseDamage, damageType, stats, armor, null, activeBuffs, currentMentalStability);

    public static float CalculateFinalDamage(
        float baseDamage,
        string damageType,
        OperatorStats stats,
        EquipmentItem? armor,
        EquipmentItem? helmet,
        ConsumableBuffs activeBuffs,
        float currentMentalStability)
    {
        ArgumentNullException.ThrowIfNull(stats);
        ArgumentNullException.ThrowIfNull(activeBuffs);
        if (!float.IsFinite(baseDamage) || baseDamage < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(baseDamage));
        ValidateDamageType(damageType);
        if (!float.IsFinite(currentMentalStability) ||
            currentMentalStability is < 0.0f or > 1.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(currentMentalStability));
        }
        if (!IsNormalized(stats.MentalTraumaResistance) ||
            !IsNormalized(stats.QuantumDamageResistance) ||
            !IsNormalized(stats.BreachDamageResistance) ||
            !float.IsFinite(stats.MaxHealth) || stats.MaxHealth <= 0.0f ||
            !float.IsFinite(stats.CurrentHealth) ||
            stats.CurrentHealth is < 0.0f || stats.CurrentHealth > stats.MaxHealth)
        {
            throw new ArgumentOutOfRangeException(nameof(stats), "Operator combat stats are invalid.");
        }

        armor?.Validate();
        helmet?.Validate();
        float mitigation = damageType switch
        {
            _ when IsDamageType(damageType, CombatDamageTypes.Physical) =>
                Mathf.Max(armor?.BallisticProtection ?? 0.0f, armor?.ImpactProtection ?? 0.0f),
            _ when IsDamageType(damageType, CombatDamageTypes.Impact) =>
                armor?.ImpactProtection ?? 0.0f,
            _ when IsDamageType(damageType, CombatDamageTypes.Slash) =>
                Mathf.Max(armor?.SlashProtection ?? 0.0f, armor?.ImpactProtection ?? 0.0f),
            _ when IsDamageType(damageType, CombatDamageTypes.Quantum) =>
                CombineResistance(
                    CombineResistance(stats.QuantumDamageResistance, armor?.QuantumResistance ?? 0.0f),
                    helmet?.QuantumResistance ?? 0.0f),
            _ when IsDamageType(damageType, CombatDamageTypes.Breach) =>
                stats.BreachDamageResistance,
            _ when IsDamageType(damageType, CombatDamageTypes.SonicSanityDrain) =>
                armor?.SonicImmunity == true || helmet?.SonicImmunity == true
                    ? 1.0f
                    : stats.MentalTraumaResistance,
            _ when IsDamageType(damageType, CombatDamageTypes.Mental) ||
                   IsDamageType(damageType, CombatDamageTypes.Panic) =>
                stats.MentalTraumaResistance,
            _ when IsDamageType(damageType, CombatDamageTypes.Hypothermia) =>
                activeBuffs.HypothermiaResistance,
            _ => throw new ArgumentOutOfRangeException(
                nameof(damageType), damageType, "Unsupported combat damage type.")
        };

        if ((IsDamageType(damageType, CombatDamageTypes.Mental) ||
             IsDamageType(damageType, CombatDamageTypes.Panic) ||
             IsDamageType(damageType, CombatDamageTypes.SonicSanityDrain)) &&
            armor?.SonicImmunity != true &&
            helmet?.SonicImmunity != true)
        {
            mitigation = CombineResistance(mitigation, activeBuffs.PanicResistanceBoost);
        }

        float finalDamage = baseDamage * (1.0f - Mathf.Clamp(mitigation, 0.0f, 1.0f));
        bool physicalDamage = IsDamageType(damageType, CombatDamageTypes.Physical) ||
                              IsDamageType(damageType, CombatDamageTypes.Impact) ||
                              IsDamageType(damageType, CombatDamageTypes.Slash);
        if (physicalDamage &&
            armor is not null &&
            armor.TryActivateStf(
                stats.CurrentHealth,
                stats.MaxHealth,
                Mathf.Max(0.0f, stats.CurrentHealth - finalDamage)))
        {
            GD.Print($"[CombatMitigationEngine] RMM STF solidified ({armor.StfDurationSeconds:F1}s).");
        }

        if (physicalDamage && armor is { StfRemainingSeconds: > 0.0f })
            finalDamage *= 1.0f - armor.StfDamageMitigation;

        if (currentMentalStability < ImaginaryNumberThreshold)
            finalDamage *= ImaginaryNumberDamageMultiplier;

        return Mathf.Max(0.0f, finalDamage);
    }

    public static float CalculateParanoiaCriticalChance(
        float baseCriticalChance,
        OperatorStats stats,
        float currentMentalStability,
        bool paranoiaGambitActive)
    {
        ArgumentNullException.ThrowIfNull(stats);
        if (!IsNormalized(baseCriticalChance) || !IsNormalized(currentMentalStability))
            throw new ArgumentOutOfRangeException(nameof(baseCriticalChance));

        float criticalChance = baseCriticalChance;
        if (paranoiaGambitActive && currentMentalStability < ImaginaryNumberThreshold)
            criticalChance += ParanoiaCriticalChanceBonus;
        if (stats.IsFractured)
            criticalChance += stats.CriticalChanceWhenFractured;
        return Mathf.Clamp(criticalChance, 0.0f, 1.0f);
    }

    private static bool IsDamageType(string actual, string expected) =>
        string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

    private static bool IsSupportedDamageType(string damageType) =>
        IsDamageType(damageType, CombatDamageTypes.Physical) ||
        IsDamageType(damageType, CombatDamageTypes.Impact) ||
        IsDamageType(damageType, CombatDamageTypes.Slash) ||
        IsDamageType(damageType, CombatDamageTypes.Quantum) ||
        IsDamageType(damageType, CombatDamageTypes.Breach) ||
        IsDamageType(damageType, CombatDamageTypes.SonicSanityDrain) ||
        IsDamageType(damageType, CombatDamageTypes.Mental) ||
        IsDamageType(damageType, CombatDamageTypes.Panic) ||
        IsDamageType(damageType, CombatDamageTypes.Hypothermia);

    private static float CombineResistance(float first, float second) =>
        1.0f - (1.0f - first) * (1.0f - second);

    private static bool IsNormalized(float value) =>
        float.IsFinite(value) && value is >= 0.0f and <= 1.0f;
}
