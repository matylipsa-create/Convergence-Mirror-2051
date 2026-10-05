using System;
using Godot;

namespace ConquerOfDarkness;

public enum PredatorTier
{
    DroneGorilla,
    SwarmLiquidGas,
    MidSmallHunter,
    BigHunter,
    Deinonychus,
    Bear,
    Shark
}

public partial class PredatorBehaviorController : Node3D
{
    [Export]
    public string BehaviorTier { get; set; } = nameof(PredatorTier.MidSmallHunter);

    [Export(PropertyHint.Range, "0.1,40.0,0.1")]
    public float BaseMovementSpeed { get; set; } = 3.5f;

    [Export(PropertyHint.Range, "0.5,12.0,0.1")]
    public float FlankRadius { get; set; } = 1.5f;

    [Export(PropertyHint.Range, "0.0,5.0,0.1")]
    public float Aggression { get; set; } = 1.0f;

    public void InitializeBehaviorForTier()
    {
        PredatorTier tier = ParseTier(BehaviorTier);
        switch (tier)
        {
            case PredatorTier.DroneGorilla:
                BaseMovementSpeed = 3.2f;
                FlankRadius = 1.2f;
                Aggression = 1.4f;
                break;
            case PredatorTier.SwarmLiquidGas:
                BaseMovementSpeed = 4.6f;
                FlankRadius = 2.0f;
                Aggression = 1.2f;
                break;
            case PredatorTier.MidSmallHunter:
                BaseMovementSpeed = 5.1f;
                FlankRadius = 1.8f;
                Aggression = 1.1f;
                break;
            case PredatorTier.BigHunter:
                BaseMovementSpeed = 6.0f;
                FlankRadius = 2.4f;
                Aggression = 1.5f;
                break;
            case PredatorTier.Deinonychus:
                BaseMovementSpeed = 7.2f;
                FlankRadius = 3.0f;
                Aggression = 1.7f;
                break;
            case PredatorTier.Bear:
                BaseMovementSpeed = 4.7f;
                FlankRadius = 1.5f;
                Aggression = 2.0f;
                break;
            case PredatorTier.Shark:
                BaseMovementSpeed = 8.5f;
                FlankRadius = 2.2f;
                Aggression = 1.9f;
                break;
            default:
                BaseMovementSpeed = 3.5f;
                FlankRadius = 1.5f;
                Aggression = 1.0f;
                break;
        }
    }

    public Vector3 ComputeFlankOffset(Vector3 targetDirection, float timeSeconds, int packIndex, int packSize)
    {
        Vector3 direction = targetDirection;
        if (Mathf.Abs(direction.Length()) < 0.0001f)
        {
            direction = Vector3.Forward;
        }

        Vector3 tangent = Vector3.Up.Cross(direction.Normalized());
        float amplitude = packSize > 1 ? FlankRadius : 0.0f;
        float wave = Mathf.Sin((timeSeconds * 2.5f) + (packIndex * 1.7f));
        return tangent * (wave * amplitude);
    }

    public Vector3 ComputeDirectTargetVector(Vector3 currentPosition, Vector3 targetPosition)
    {
        Vector3 vector = targetPosition - currentPosition;
        if (vector.LengthSquared() < 0.0001f)
        {
            return Vector3.Forward;
        }

        return vector.Normalized();
    }

    public Vector3 ComputeChargeVector(Vector3 targetDirection, float lineBreakStrength = 1.0f)
    {
        Vector3 direction = targetDirection;
        if (Mathf.Abs(direction.Length()) < 0.0001f)
        {
            direction = Vector3.Forward;
        }

        return direction.Normalized() * (1.0f + Aggression * lineBreakStrength);
    }

    public Vector3 ComputePackVector(Vector3 currentPosition, Vector3 targetPosition, float timeSeconds, int packIndex, int packSize)
    {
        Vector3 direct = ComputeDirectTargetVector(currentPosition, targetPosition);
        Vector3 flank = ComputeFlankOffset(direct, timeSeconds, packIndex, packSize);
        Vector3 combined = direct + flank;
        if (combined.LengthSquared() < 0.0001f)
        {
            return direct;
        }

        return combined.Normalized();
    }

    public static PredatorTier ParseTier(string value)
    {
        if (Enum.TryParse(value, true, out PredatorTier tier))
        {
            return tier;
        }

        return PredatorTier.MidSmallHunter;
    }
}
