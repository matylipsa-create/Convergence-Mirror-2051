using System;
using ConquerOfDarkness.Data.DTOs;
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
    private const float StablePressureEnterThreshold = 0.75f;
    private const float StablePressureExitThreshold = 0.50f;
    private const int MinimumNearbyUnits = 40;
    private const int MaximumNearbyUnits = 60;
    private static readonly BreachDirectorRulesDto DefaultRules = new()
    {
        ImaginaryStabilityThreshold = ImaginaryNumberThreshold,
        StableStabilityThreshold = StableOperatorThreshold,
        LowStabilitySpawnPressure = 0.85f,
        StableSpawnPressure = 1.25f,
        MinimumNearbyHordeUnits = MinimumNearbyUnits,
        MaximumNearbyHordeUnits = MaximumNearbyUnits
    };

    [Signal]
    public delegate void DistortionTriggeredEventHandler(float phantomUiJitter);

    private bool _distortionWasActive;
    private bool _stablePressureActive;
    private BreachDirectorRulesDto _rules = DefaultRules;

    public void Configure(BreachDirectorRulesDto rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (!float.IsFinite(rules.ImaginaryStabilityThreshold) ||
            rules.ImaginaryStabilityThreshold is <= 0.0f or >= 1.0f ||
            !float.IsFinite(rules.StableStabilityThreshold) ||
            rules.StableStabilityThreshold <= rules.ImaginaryStabilityThreshold ||
            rules.StableStabilityThreshold > 1.0f ||
            !float.IsFinite(rules.LowStabilitySpawnPressure) ||
            rules.LowStabilitySpawnPressure <= 0.0f ||
            !float.IsFinite(rules.StableSpawnPressure) ||
            rules.StableSpawnPressure < 1.0f ||
            rules.MinimumNearbyHordeUnits < 1 ||
            rules.MaximumNearbyHordeUnits < rules.MinimumNearbyHordeUnits)
        {
            throw new ArgumentException("Breach director rules are invalid.", nameof(rules));
        }

        _rules = rules;
        _distortionWasActive = false;
        _stablePressureActive = false;
    }

    public BreachDirective Evaluate(float mentalStability)
    {
        BreachDirective calculated = CalculateDirective(mentalStability, _rules);
        if (!_stablePressureActive && mentalStability >= StablePressureEnterThreshold)
            _stablePressureActive = true;
        else if (_stablePressureActive && mentalStability < StablePressureExitThreshold)
            _stablePressureActive = false;

        float spawnPressure = calculated.EnableSonicDistortion
            ? _rules.LowStabilitySpawnPressure
            : _stablePressureActive
                ? _rules.StableSpawnPressure
                : 1.0f;
        BreachDirective directive = calculated with
        {
            SpawnPressureMultiplier = spawnPressure
        };
        if (directive.EnableSonicDistortion && !_distortionWasActive)
        {
            GD.Print("[BreachDirectorAI] Imaginary threshold crossed; activating sonic distortion.");
            EmitSignal(SignalName.DistortionTriggered, directive.PhantomUiJitter);
        }
        _distortionWasActive = directive.EnableSonicDistortion;
        return directive;
    }

    public static BreachDirective CalculateDirective(float mentalStability)
        => CalculateDirective(mentalStability, DefaultRules);

    public static BreachDirective CalculateDirective(
        float mentalStability,
        BreachDirectorRulesDto rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (!float.IsFinite(mentalStability) || mentalStability is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(mentalStability));

        bool distortionActive = mentalStability < rules.ImaginaryStabilityThreshold;
        float spawnPressure = mentalStability >= rules.StableStabilityThreshold
            ? rules.StableSpawnPressure
            : distortionActive ? rules.LowStabilitySpawnPressure : 1.0f;
        int recommendedUnits = Mathf.Clamp(
            Mathf.RoundToInt(rules.MinimumNearbyHordeUnits +
                (rules.MaximumNearbyHordeUnits - rules.MinimumNearbyHordeUnits) * mentalStability),
            rules.MinimumNearbyHordeUnits,
            rules.MaximumNearbyHordeUnits);
        float jitter = distortionActive
            ? Mathf.Clamp(
                (rules.ImaginaryStabilityThreshold - mentalStability) / rules.ImaginaryStabilityThreshold,
                0.0f,
                1.0f)
            : 0.0f;

        return new BreachDirective(
            spawnPressure,
            recommendedUnits,
            distortionActive,
            jitter);
    }
}
