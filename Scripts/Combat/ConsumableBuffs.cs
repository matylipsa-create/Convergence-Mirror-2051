using System;

namespace ConquerOfDarkness;

public sealed class ConsumableBuffs
{
    private float _medicalRemainingSeconds;
    private float _foodRemainingSeconds;

    public float PanicResistanceBoost { get; private set; }
    public float MaxHpBuffPercentage { get; private set; }
    public float HypothermiaResistance { get; private set; }
    public float PassiveRegenRateBoost { get; private set; }
    public float MoveSpeedBoost { get; private set; }
    public float HudJitterReduction { get; private set; }
    public float MedicalRemainingSeconds => _medicalRemainingSeconds;
    public float FoodRemainingSeconds => _foodRemainingSeconds;

    public bool Apply(ConsumableItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.Validate();

        bool appliedTimedBuff = false;
        if (item.PanicResistanceBoost > 0.0f || item.HudJitterReduction > 0.0f)
        {
            PanicResistanceBoost = CombineResistance(PanicResistanceBoost, item.PanicResistanceBoost);
            HudJitterReduction = CombineResistance(HudJitterReduction, item.HudJitterReduction);
            _medicalRemainingSeconds = MathF.Max(
                _medicalRemainingSeconds,
                item.EffectiveBuffDurationSeconds);
            appliedTimedBuff = true;
        }

        if (item.MaxHpBuffPercentage > 0.0f ||
            item.HypothermiaResistance > 0.0f ||
            item.PassiveRegenRateBoost > 0.0f ||
            item.MoveSpeedBoost > 0.0f)
        {
            MaxHpBuffPercentage = MathF.Max(MaxHpBuffPercentage, item.MaxHpBuffPercentage);
            HypothermiaResistance = CombineResistance(
                HypothermiaResistance, item.HypothermiaResistance);
            PassiveRegenRateBoost = MathF.Max(
                PassiveRegenRateBoost, item.PassiveRegenRateBoost);
            MoveSpeedBoost = MathF.Max(MoveSpeedBoost, item.MoveSpeedBoost);
            _foodRemainingSeconds = MathF.Max(
                _foodRemainingSeconds,
                item.EffectiveBuffDurationSeconds);
            appliedTimedBuff = true;
        }

        return appliedTimedBuff;
    }

    public bool AdvanceTime(float deltaSeconds)
    {
        if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds));

        bool statsChanged = false;
        if (_medicalRemainingSeconds > 0.0f)
        {
            _medicalRemainingSeconds = MathF.Max(0.0f, _medicalRemainingSeconds - deltaSeconds);
            if (_medicalRemainingSeconds == 0.0f)
            {
                PanicResistanceBoost = 0.0f;
                HudJitterReduction = 0.0f;
                statsChanged = true;
            }
        }

        if (_foodRemainingSeconds > 0.0f)
        {
            _foodRemainingSeconds = MathF.Max(0.0f, _foodRemainingSeconds - deltaSeconds);
            if (_foodRemainingSeconds == 0.0f)
            {
                MaxHpBuffPercentage = 0.0f;
                HypothermiaResistance = 0.0f;
                PassiveRegenRateBoost = 0.0f;
                MoveSpeedBoost = 0.0f;
                statsChanged = true;
            }
        }

        return statsChanged;
    }

    private static float CombineResistance(float first, float second) =>
        1.0f - (1.0f - first) * (1.0f - second);
}
