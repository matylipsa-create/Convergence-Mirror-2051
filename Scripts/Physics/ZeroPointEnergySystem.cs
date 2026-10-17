using System;
using Godot;

namespace ConquerOfDarkness.Physics;

[GlobalClass]
public partial class ZeroPointEnergySystem : Node
{
    [Export]
    public bool IsEnabled { get; set; }

    [Export(PropertyHint.Range, "0,1000,0.1")]
    public float EnergyUnitsPerSecond { get; set; }

    public float GenerateEnergy(float deltaSeconds, float availableCapacity)
    {
        if (!float.IsFinite(EnergyUnitsPerSecond) || EnergyUnitsPerSecond < 0.0f)
            throw new InvalidOperationException(
                $"{nameof(ZeroPointEnergySystem)} has an invalid conversion rate.");
        if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
        if (!float.IsFinite(availableCapacity) || availableCapacity < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(availableCapacity));
        if (!IsEnabled || deltaSeconds == 0.0f || availableCapacity == 0.0f)
            return 0.0f;

        return Mathf.Min(EnergyUnitsPerSecond * deltaSeconds, availableCapacity);
    }
}
