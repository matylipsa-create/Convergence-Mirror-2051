using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum BreachState
{
    Stable,
    FractureWarning,
    BreachDrift,
    Catastrophic
}

public sealed class BreachAtmosphereProfile
{
    public float Exposure { get; set; } = 1.0f;
    public float Saturation { get; set; } = 1.0f;
    public float Contrast { get; set; } = 1.0f;
    public float FogDensity { get; set; } = 0.02f;
    public float SkyTintRed { get; set; } = 0.7f;
    public float SkyTintGreen { get; set; } = 0.7f;
    public float SkyTintBlue { get; set; } = 0.9f;
    public float ChromaticAberration { get; set; } = 0.0f;
    public float ParticlesBoost { get; set; } = 1.0f;
    public float BloomStrength { get; set; } = 0.8f;
    public float AmbientLightIntensity { get; set; } = 1.0f;
}

public partial class HorizonAtmosphereController : Node
{
    private readonly Dictionary<BreachState, BreachAtmosphereProfile> _profiles = new();

    [Export]
    public float BreachDistance { get; set; } = 100.0f;

    [Export]
    public float MaxBreachingDistance { get; set; } = 250.0f;

    [Export]
    public float BlendSpeed { get; set; } = 2.0f;

    [Export]
    public bool Enabled { get; set; } = true;

    private BreachAtmosphereProfile _currentProfile = new();
    private BreachState _currentState = BreachState.Stable;
    private WorldEnvironment? _worldEnvironment;
    private Camera3D? _camera;
    private Godot.Environment? _environment;
    private ColorRect? _vignetteOverlay;

    public HorizonAtmosphereController()
    {
        BuildProfiles();
        _currentProfile = _profiles[BreachState.Stable];
    }

    public override void _Ready()
    {
        _worldEnvironment = GetNodeOrNull<WorldEnvironment>("WorldEnvironment");
        _camera = GetNodeOrNull<Camera3D>("../Camera3D") ?? GetTree().CurrentScene?.GetNodeOrNull<Camera3D>("Camera3D");

        if (_worldEnvironment is not null)
        {
            _environment = _worldEnvironment.Environment;
        }

        if (_environment is null)
        {
            _environment = new Godot.Environment();
            if (_worldEnvironment is null)
            {
                _worldEnvironment = new WorldEnvironment();
                AddChild(_worldEnvironment);
            }

            _worldEnvironment.Environment = _environment;
        }

        SetupPostProcessDefaults();
        ApplyProfile(_profiles[BreachState.Stable]);
    }

    public override void _Process(double delta)
    {
        if (!Enabled)
        {
            return;
        }

        float tension = Orchestrator.Instance?.CrisisTension ?? 0.0f;
        float campaignFactor = Orchestrator.Instance?.Campaign?.CurrentRegion is not null ? 0.35f : 0.0f;
        float breachFactor = Mathf.Clamp(1.0f - (BreachDistance / Mathf.Max(0.01f, MaxBreachingDistance)), 0.0f, 1.0f);
        float composite = Mathf.Clamp(tension + campaignFactor + breachFactor, 0.0f, 1.0f);
        BreachState newState = EvaluateState(composite);
        if (newState != _currentState)
        {
            _currentState = newState;
        }

        BreachAtmosphereProfile target = _profiles[_currentState];
        _currentProfile = InterpolateProfile(_currentProfile, target, (float)delta * BlendSpeed);
        ApplyProfile(_currentProfile);
    }

    public void SetBreachState(BreachState state)
    {
        _currentState = state;
        ApplyProfile(_profiles[state]);
    }

    public void SetBreachingDistance(float distance)
    {
        BreachDistance = Math.Max(0.0f, distance);
    }

    private void BuildProfiles()
    {
        _profiles[BreachState.Stable] = new BreachAtmosphereProfile
        {
            Exposure = 1.0f,
            Saturation = 1.0f,
            Contrast = 1.0f,
            FogDensity = 0.015f,
            SkyTintRed = 0.74f,
            SkyTintGreen = 0.78f,
            SkyTintBlue = 0.88f,
            ChromaticAberration = 0.0f,
            ParticlesBoost = 1.0f,
            BloomStrength = 0.8f,
            AmbientLightIntensity = 1.0f
        };

        _profiles[BreachState.FractureWarning] = new BreachAtmosphereProfile
        {
            Exposure = 1.12f,
            Saturation = 1.22f,
            Contrast = 1.25f,
            FogDensity = 0.024f,
            SkyTintRed = 0.9f,
            SkyTintGreen = 0.68f,
            SkyTintBlue = 0.92f,
            ChromaticAberration = 0.06f,
            ParticlesBoost = 1.35f,
            BloomStrength = 1.25f,
            AmbientLightIntensity = 1.2f
        };

        _profiles[BreachState.BreachDrift] = new BreachAtmosphereProfile
        {
            Exposure = 1.25f,
            Saturation = 1.48f,
            Contrast = 1.5f,
            FogDensity = 0.038f,
            SkyTintRed = 1.1f,
            SkyTintGreen = 0.55f,
            SkyTintBlue = 0.78f,
            ChromaticAberration = 0.12f,
            ParticlesBoost = 1.7f,
            BloomStrength = 1.8f,
            AmbientLightIntensity = 1.45f
        };

        _profiles[BreachState.Catastrophic] = new BreachAtmosphereProfile
        {
            Exposure = 1.52f,
            Saturation = 1.8f,
            Contrast = 1.8f,
            FogDensity = 0.06f,
            SkyTintRed = 1.3f,
            SkyTintGreen = 0.32f,
            SkyTintBlue = 0.48f,
            ChromaticAberration = 0.22f,
            ParticlesBoost = 2.2f,
            BloomStrength = 2.6f,
            AmbientLightIntensity = 1.9f
        };
    }

    private BreachState EvaluateState(float value)
    {
        if (value >= 0.82f)
        {
            return BreachState.Catastrophic;
        }

        if (value >= 0.55f)
        {
            return BreachState.BreachDrift;
        }

        if (value >= 0.25f)
        {
            return BreachState.FractureWarning;
        }

        return BreachState.Stable;
    }

    private BreachAtmosphereProfile InterpolateProfile(
        BreachAtmosphereProfile from,
        BreachAtmosphereProfile to,
        float blendFactor)
    {
        return new BreachAtmosphereProfile
        {
            Exposure = Mathf.Lerp(from.Exposure, to.Exposure, blendFactor),
            Saturation = Mathf.Lerp(from.Saturation, to.Saturation, blendFactor),
            Contrast = Mathf.Lerp(from.Contrast, to.Contrast, blendFactor),
            FogDensity = Mathf.Lerp(from.FogDensity, to.FogDensity, blendFactor),
            SkyTintRed = Mathf.Lerp(from.SkyTintRed, to.SkyTintRed, blendFactor),
            SkyTintGreen = Mathf.Lerp(from.SkyTintGreen, to.SkyTintGreen, blendFactor),
            SkyTintBlue = Mathf.Lerp(from.SkyTintBlue, to.SkyTintBlue, blendFactor),
            ChromaticAberration = Mathf.Lerp(from.ChromaticAberration, to.ChromaticAberration, blendFactor),
            ParticlesBoost = Mathf.Lerp(from.ParticlesBoost, to.ParticlesBoost, blendFactor),
            BloomStrength = Mathf.Lerp(from.BloomStrength, to.BloomStrength, blendFactor),
            AmbientLightIntensity = Mathf.Lerp(from.AmbientLightIntensity, to.AmbientLightIntensity, blendFactor)
        };
    }

    private void ApplyProfile(BreachAtmosphereProfile profile)
    {
        if (_environment is null)
        {
            return;
        }

        _environment.AmbientLightEnergy = profile.AmbientLightIntensity;
        _environment.AdjustmentEnabled = true;
        _environment.AdjustmentBrightness = profile.Exposure;
        _environment.AdjustmentContrast = profile.Contrast;
        _environment.AdjustmentSaturation = profile.Saturation;
        _environment.BackgroundMode = Godot.Environment.BGMode.ClearColor;
        _environment.BackgroundColor = new Color(
            Mathf.Clamp(profile.SkyTintRed, 0.0f, 1.0f),
            Mathf.Clamp(profile.SkyTintGreen, 0.0f, 1.0f),
            Mathf.Clamp(profile.SkyTintBlue, 0.0f, 1.0f),
            1.0f);

        if (_camera is not null)
        {
            _camera.Environment = _environment;
        }

        if (_environment.FogEnabled)
        {
            _environment.FogLightColor = new Color(
                Mathf.Clamp(profile.SkyTintRed, 0.0f, 1.0f),
                Mathf.Clamp(profile.SkyTintGreen, 0.0f, 1.0f),
                Mathf.Clamp(profile.SkyTintBlue, 0.0f, 1.0f),
                1.0f);
            _environment.FogDensity = profile.FogDensity;
        }

        if (_camera is not null)
        {
            ShaderMaterial? material = _camera.GetNodeOrNull<ShaderMaterial>("/root/World/AtmosphereMaterial");
            if (material is not null)
            {
                material.SetShaderParameter("chromatic_aberration", profile.ChromaticAberration);
                material.SetShaderParameter("bloom_strength", profile.BloomStrength);
            }
        }
    }

    private void SetupPostProcessDefaults()
    {
        if (_environment is null)
        {
            return;
        }

        _environment.TonemapMode = Godot.Environment.ToneMapper.Linear;
        _environment.FogEnabled = true;
        _environment.FogLightColor = new Color(0.74f, 0.78f, 0.88f);
        _environment.FogDensity = 0.015f;
        _environment.SsaoEnabled = true;
        _environment.SsaoIntensity = 0.8f;
        _environment.AmbientLightEnergy = 1.0f;
    }
}
