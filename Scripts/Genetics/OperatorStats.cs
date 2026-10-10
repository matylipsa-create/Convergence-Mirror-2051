namespace ConquerOfDarkness;

public sealed class OperatorStats
{
    public float MaxHealth { get; set; } = 100.0f;
    public float CurrentHealth { get; set; } = 100.0f;
    public float MovementSpeed { get; set; } = 5.0f;
    public float AdrenalineRechargeRate { get; set; } = 1.0f;
    public float MentalTraumaResistance { get; set; } = 1.0f;
    public float QuantumDamageResistance { get; set; }
    public float BreachDamageResistance { get; set; }
    public float ImaginaryTransitionRate { get; set; } = 1.0f;
    public float CriticalChanceWhenFractured { get; set; }
    public float PassiveRegenerationPerSecond { get; set; }
    public float CraftingSpeed { get; set; } = 1.0f;
    public float RadiationResistance { get; set; }
    public float VisualJitterFactor { get; set; }
    public float CurrentMentalStability { get; set; } = 1.0f;
    public float VisualInstabilityFactor { get; set; }
    public bool IsFractured { get; set; }
    public bool IsBiologicalToxinImmune { get; set; }
    public bool IsRadiationPoisoningImmuneInTerrestrialRuins { get; set; }
}
