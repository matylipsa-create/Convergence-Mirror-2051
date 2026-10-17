using System;
using Godot;

namespace ConquerOfDarkness.Physics;

[GlobalClass]
public partial class AntimatterEngineSystem : Node
{
    private const float EnergyUnitsPerJoule = 1.0e-12f;
    private const double JoulesPerGramOfAntimatter =
        2.0 * 0.001 * 299792458.0 * 299792458.0;

    [Export(PropertyHint.Range, "0.001,100,0.001")]
    public float MaximumAntimatterGrams { get; set; } = 1.0f;

    [Export(PropertyHint.Range, "0,100000,1")]
    public float InitialAntimatterGrams { get; set; }

    public float CurrentAntimatterGrams { get; private set; }

    public static float EnergyUnitsPerAntimatterGram =>
        (float)(JoulesPerGramOfAntimatter * EnergyUnitsPerJoule);

    public override void _Ready()
    {
        ValidateConfiguration();
        CurrentAntimatterGrams = InitialAntimatterGrams;
    }

    public float Refuel(float grams)
    {
        ValidateConfiguration();
        if (!float.IsFinite(grams) || grams < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(grams));

        float accepted = Mathf.Min(grams, MaximumAntimatterGrams - CurrentAntimatterGrams);
        CurrentAntimatterGrams += accepted;
        return accepted;
    }

    public bool TryGenerateEnergy(
        float requestedGrams,
        float availableEnergyCapacity,
        out float energyGenerated)
    {
        ValidateConfiguration();
        if (!float.IsFinite(requestedGrams) || requestedGrams <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(requestedGrams));
        if (!float.IsFinite(availableEnergyCapacity) || availableEnergyCapacity < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(availableEnergyCapacity));

        energyGenerated = 0.0f;
        if (requestedGrams > CurrentAntimatterGrams || availableEnergyCapacity <= 0.0f)
            return false;

        float gramsAccepted = Mathf.Min(
            requestedGrams,
            availableEnergyCapacity / EnergyUnitsPerAntimatterGram);
        if (gramsAccepted <= 0.0f)
            return false;

        energyGenerated = gramsAccepted * EnergyUnitsPerAntimatterGram;
        CurrentAntimatterGrams -= gramsAccepted;
        return true;
    }

    private void ValidateConfiguration()
    {
        if (!float.IsFinite(MaximumAntimatterGrams) || MaximumAntimatterGrams <= 0.0f ||
            !float.IsFinite(InitialAntimatterGrams) ||
            InitialAntimatterGrams < 0.0f ||
            InitialAntimatterGrams > MaximumAntimatterGrams ||
            CurrentAntimatterGrams < 0.0f ||
            CurrentAntimatterGrams > MaximumAntimatterGrams)
        {
            throw new InvalidOperationException(
                $"{nameof(AntimatterEngineSystem)} has invalid fuel configuration.");
        }
    }
}
