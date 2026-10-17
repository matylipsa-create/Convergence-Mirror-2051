using System;
using Godot;

namespace ConquerOfDarkness.Physics;

[GlobalClass]
public partial class MHDShieldSystem : Node
{
    [Signal]
    public delegate void ShieldStrengthChangedEventHandler(float current, float maximum);

    [Signal]
    public delegate void ShieldDepletedEventHandler();

    [Export(PropertyHint.Range, "1,10000,1")]
    public float MaximumShieldStrength { get; set; } = 100.0f;

    [Export(PropertyHint.Range, "0.001,100,0.001")]
    public float EnergyCostPerDamage { get; set; } = 0.1f;

    [Export]
    public bool StartActive { get; set; }

    public float CurrentShieldStrength { get; private set; } = 100.0f;
    public bool IsActive { get; private set; }

    public override void _Ready()
    {
        ValidateConfiguration();
        CurrentShieldStrength = MaximumShieldStrength;
        IsActive = StartActive;
    }

    public bool TryActivate()
    {
        ValidateConfiguration();
        if (CurrentShieldStrength <= 0.0f)
            return false;
        IsActive = true;
        return true;
    }

    public void Deactivate() => IsActive = false;

    public bool TryAbsorb(
        float incomingDamage,
        float availableEnergy,
        out float remainingDamage,
        out float energyConsumed)
    {
        ValidateConfiguration();
        if (!float.IsFinite(incomingDamage) || incomingDamage < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(incomingDamage));
        if (!float.IsFinite(availableEnergy) || availableEnergy < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(availableEnergy));

        remainingDamage = incomingDamage;
        energyConsumed = 0.0f;
        if (!IsActive || incomingDamage == 0.0f || CurrentShieldStrength <= 0.0f)
            return false;

        float absorbableByEnergy = availableEnergy / EnergyCostPerDamage;
        float absorbed = Mathf.Min(
            incomingDamage,
            Mathf.Min(CurrentShieldStrength, absorbableByEnergy));
        if (absorbed <= 0.0f)
            return false;

        CurrentShieldStrength -= absorbed;
        energyConsumed = absorbed * EnergyCostPerDamage;
        remainingDamage = incomingDamage - absorbed;
        EmitSignal(SignalName.ShieldStrengthChanged, CurrentShieldStrength, MaximumShieldStrength);

        if (CurrentShieldStrength <= 0.0f)
        {
            IsActive = false;
            EmitSignal(SignalName.ShieldDepleted);
        }

        return true;
    }

    private void ValidateConfiguration()
    {
        if (!float.IsFinite(MaximumShieldStrength) || MaximumShieldStrength <= 0.0f ||
            !float.IsFinite(EnergyCostPerDamage) || EnergyCostPerDamage <= 0.0f ||
            !float.IsFinite(CurrentShieldStrength) ||
            CurrentShieldStrength < 0.0f ||
            CurrentShieldStrength > MaximumShieldStrength)
        {
            throw new InvalidOperationException(
                $"{nameof(MHDShieldSystem)} has invalid shield configuration.");
        }
    }
}
