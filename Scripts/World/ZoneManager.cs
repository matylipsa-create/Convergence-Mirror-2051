using System;
using Godot;
using ConquerOfDarkness.Core;

namespace ConquerOfDarkness.World;

public enum AegisZoneLevel
{
    Safe,
    Low,
    Medium,
    High,
    PrimaryBreach
}

public readonly record struct ZoneAssessment(
    AegisZoneLevel Level,
    float AegisEfficiency,
    float SystemGlitchLevel);

[GlobalClass]
public partial class ZoneManager : Node
{
    [Signal]
    public delegate void ZoneAssessmentChangedEventHandler(int level, float aegisEfficiency, float glitchLevel);

    public ZoneAssessment CurrentAssessment { get; private set; } =
        new(AegisZoneLevel.Safe, 1.0f, 0.0f);

    public ZoneAssessment Assess(
        AegisZoneLevel level,
        float baseEfficiency = 1.0f,
        float baseGlitchLevel = 0.0f)
    {
        CurrentAssessment = Calculate(level, baseEfficiency, baseGlitchLevel);
        EmitSignal(
            SignalName.ZoneAssessmentChanged,
            (int)CurrentAssessment.Level,
            CurrentAssessment.AegisEfficiency,
            CurrentAssessment.SystemGlitchLevel);

        EventBus eventBus = EventBus.Instance;
        eventBus.EmitStatChanged("AegisEfficiency", CurrentAssessment.AegisEfficiency);
        eventBus.EmitStatChanged("SystemGlitchLevel", CurrentAssessment.SystemGlitchLevel);
        return CurrentAssessment;
    }

    public static ZoneAssessment Calculate(
        AegisZoneLevel level,
        float baseEfficiency = 1.0f,
        float baseGlitchLevel = 0.0f)
    {
        if (!Enum.IsDefined(level))
            throw new ArgumentOutOfRangeException(nameof(level), level, "Unknown A.E.G.I.S. zone.");
        if (!float.IsFinite(baseEfficiency) || baseEfficiency is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(baseEfficiency));
        if (!float.IsFinite(baseGlitchLevel) || baseGlitchLevel is < 0.0f or > 100.0f)
            throw new ArgumentOutOfRangeException(nameof(baseGlitchLevel));

        (float efficiencyMultiplier, float minimumGlitch) = level switch
        {
            AegisZoneLevel.Safe => (1.0f, 0.0f),
            AegisZoneLevel.Low => (0.95f, 5.0f),
            AegisZoneLevel.Medium => (0.85f, 20.0f),
            AegisZoneLevel.High => (0.65f, 50.0f),
            AegisZoneLevel.PrimaryBreach => (0.4f, 80.0f),
            _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Unknown A.E.G.I.S. zone.")
        };

        return new ZoneAssessment(
            level,
            Mathf.Clamp(baseEfficiency * efficiencyMultiplier, 0.0f, 1.0f),
            Mathf.Clamp(Mathf.Max(baseGlitchLevel, minimumGlitch), 0.0f, 100.0f));
    }
}
