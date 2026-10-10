using System;
using Godot;

namespace ConquerOfDarkness;

public readonly record struct BreachDirective(
    float SpawnPressureMultiplier,
    int RecommendedNearbyHordeUnits,
    bool EnableSonicDistortion,
    float PhantomUiJitter);

[GlobalClass]
public partial class BreachDirectorAI : Node
{
    private const float ImaginaryNumberThreshold = 0.30f;
    private const float StableOperatorThreshold = 0.70f;
    private const int MinimumNearbyUnits = 40;
    private const int MaximumNearbyUnits = 60;

    [Signal]
    public delegate void DistortionTriggeredEventHandler(float phantomUiJitter);

    private bool _distortionWasActive;

    public BreachDirective Evaluate(float mentalStability)
    {
        BreachDirective directive = CalculateDirective(mentalStability);
        if (directive.EnableSonicDistortion && !_distortionWasActive)
        {
            GD.Print("[BreachDirectorAI] Imaginary threshold crossed; activating sonic distortion.");
            EmitSignal(SignalName.DistortionTriggered, directive.PhantomUiJitter);
        }
        _distortionWasActive = directive.EnableSonicDistortion;
        return directive;
    }

    public static BreachDirective CalculateDirective(float mentalStability)
    {
        if (!float.IsFinite(mentalStability) || mentalStability is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(mentalStability));

        bool distortionActive = mentalStability < ImaginaryNumberThreshold;
        float spawnPressure = mentalStability >= StableOperatorThreshold
            ? 1.25f
            : distortionActive ? 0.85f : 1.0f;
        int recommendedUnits = Mathf.Clamp(
            Mathf.RoundToInt(MinimumNearbyUnits +
                (MaximumNearbyUnits - MinimumNearbyUnits) * mentalStability),
            MinimumNearbyUnits,
            MaximumNearbyUnits);
        float jitter = distortionActive
            ? Mathf.Clamp((ImaginaryNumberThreshold - mentalStability) / ImaginaryNumberThreshold, 0.0f, 1.0f)
            : 0.0f;

        return new BreachDirective(
            spawnPressure,
            recommendedUnits,
            distortionActive,
            jitter);
    }
}
