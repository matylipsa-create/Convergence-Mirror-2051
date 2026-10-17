using System;

namespace ConquerOfDarkness.Physics;

public sealed class NegentropySTFSystem
{
    private bool _triggerArmed = true;

    public float RemainingSeconds { get; private set; }
    public bool IsSolidified => RemainingSeconds > 0.0f;

    public bool TryActivate(
        float currentHealth,
        float maximumHealth,
        float projectedHealth,
        float healthThreshold,
        float durationSeconds)
    {
        if (!float.IsFinite(currentHealth) ||
            !float.IsFinite(maximumHealth) || maximumHealth <= 0.0f ||
            !float.IsFinite(projectedHealth) ||
            !float.IsFinite(healthThreshold) || healthThreshold is < 0.0f or > 1.0f ||
            !float.IsFinite(durationSeconds) || durationSeconds < 0.0f ||
            currentHealth < 0.0f || currentHealth > maximumHealth ||
            projectedHealth < 0.0f || projectedHealth > maximumHealth)
        {
            throw new ArgumentOutOfRangeException(nameof(currentHealth), "STF input is invalid.");
        }

        if (healthThreshold <= 0.0f || durationSeconds <= 0.0f || IsSolidified)
            return false;

        float thresholdHealth = maximumHealth * healthThreshold;
        if (currentHealth > thresholdHealth)
            _triggerArmed = true;
        if (!_triggerArmed || projectedHealth > thresholdHealth)
            return false;

        _triggerArmed = false;
        RemainingSeconds = durationSeconds;
        return true;
    }

    public void AdvanceTime(float deltaSeconds)
    {
        if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds));

        RemainingSeconds = MathF.Max(0.0f, RemainingSeconds - deltaSeconds);
    }
}
