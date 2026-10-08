using System;
using System.Collections.Generic;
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
    Shark,
    Wolf,
    Tiger,
    Raptor,
    Hyena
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

    [Export(PropertyHint.Range, "1,8,1")]
    public int PackSize { get; set; } = 4;

    [Export(PropertyHint.Range, "1,10,1")]
    public int BurstCount { get; set; } = 3;

    [Export(PropertyHint.Range, "0.02,1.0,0.01")]
    public float BurstIntervalSeconds { get; set; } = 0.08f;

    [Export(PropertyHint.Range, "1.0,60.0,0.5")]
    public float TigerMinimumAttackIntervalSeconds { get; set; } = 20.0f;

    [Export(PropertyHint.Range, "1.0,60.0,0.5")]
    public float TigerMaximumAttackIntervalSeconds { get; set; } = 40.0f;

    public bool IsRetreating { get; private set; }

    private float _retreatRemaining;

    public override void _Process(double delta)
    {
        if (!IsRetreating)
            return;

        _retreatRemaining = Mathf.Max(0.0f, _retreatRemaining - (float)delta);
        if (_retreatRemaining <= 0.0f)
            IsRetreating = false;
    }

    public void InitializeBehaviorForTier()
    {
        PredatorTier tier = ParseTier(BehaviorTier);
        if (tier == PredatorTier.Wolf)
        {
            BaseMovementSpeed = 6.5f;
            Aggression = 1.3f;
            PackSize = 4;
            return;
        }

        if (tier == PredatorTier.Tiger)
        {
            BaseMovementSpeed = 7.0f;
            Aggression = 1.6f;
            return;
        }

        if (tier == PredatorTier.Raptor)
        {
            BaseMovementSpeed = 8.0f;
            Aggression = 1.5f;
            BurstCount = 3;
            BurstIntervalSeconds = 0.08f;
            return;
        }

        if (tier == PredatorTier.Hyena)
        {
            BaseMovementSpeed = 5.5f;
            Aggression = 1.1f;
            return;
        }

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

    public float GetAttackIntervalSeconds()
    {
        PredatorTier tier = ParseTier(BehaviorTier);
        return tier switch
        {
            PredatorTier.Wolf => 1.5f,
            PredatorTier.Tiger => (float)GD.RandRange(
                TigerMinimumAttackIntervalSeconds,
                Mathf.Max(TigerMinimumAttackIntervalSeconds, TigerMaximumAttackIntervalSeconds)),
            PredatorTier.Raptor => Mathf.Max(0.02f, BurstIntervalSeconds),
            PredatorTier.Hyena => 1.0f,
            _ => 1.0f
        };
    }

    public int GetPackAttackerIndex(int attackCycle)
    {
        if (attackCycle < 0)
            throw new ArgumentOutOfRangeException(nameof(attackCycle));

        return attackCycle % Mathf.Max(1, PackSize);
    }

    public bool ShouldPrioritizeWoundedTargets() =>
        ParseTier(BehaviorTier) == PredatorTier.Hyena;

    public bool ShouldRetreatAfterAttack() =>
        ParseTier(BehaviorTier) == PredatorTier.Tiger;

    public void BeginRetreat(float durationSeconds)
    {
        if (ParseTier(BehaviorTier) != PredatorTier.Tiger)
            return;
        if (!float.IsFinite(durationSeconds) || durationSeconds <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));

        _retreatRemaining = durationSeconds;
        IsRetreating = true;
    }

    internal void ResetForPool()
    {
        IsRetreating = false;
        _retreatRemaining = 0.0f;
    }

    public int GetBurstCount() =>
        ParseTier(BehaviorTier) == PredatorTier.Raptor ? Mathf.Max(1, BurstCount) : 1;

    public static Node3D? SelectWoundedTarget(
        IEnumerable<(Node3D Target, float HealthRatio)> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        Node3D? selected = null;
        float lowestHealthRatio = float.PositiveInfinity;
        foreach ((Node3D target, float healthRatio) in candidates)
        {
            if (!GodotObject.IsInstanceValid(target) || !float.IsFinite(healthRatio))
                continue;

            float normalizedHealth = Mathf.Clamp(healthRatio, 0.0f, 1.0f);
            if (normalizedHealth >= lowestHealthRatio)
                continue;

            lowestHealthRatio = normalizedHealth;
            selected = target;
        }

        return selected;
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
