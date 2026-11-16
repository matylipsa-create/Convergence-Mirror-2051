using System;
using ConquerOfDarkness;
using Godot;
using Convergence.Core;

namespace Convergence.Binders;

public partial class MusicSfXBinderAgent : Node, ISynapseAgent
{
    private MusicManager? _musicManager;

    public string AgentName => "Music_SFX_Synapse";
    public AgentBias Bias => AgentBias.Immersion;
    public bool IsActive { get; set; } = true;
    public float CurrentTension { get; private set; }
    public HorrorLevel CurrentHorror { get; private set; } = HorrorLevel.Calm;
    public float HorrorIntensity { get; private set; }

    public void InitializeSynapse()
    {
        CurrentTension = 0.0f;
        GD.Print($"[{AgentName}] Música adaptativa lista.");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        CurrentTension = Mathf.Clamp(telemetry.CurrentTensionLevel, 0.0f, 1.0f);
        HorrorIntensity = Mathf.Clamp(telemetry.HorrorIntensity, 0.0f, 1.0f);
        if (telemetry.ClaustrophobiaLevel > 0.5f)
        {
            HorrorIntensity = Mathf.Clamp(
                Mathf.Max(HorrorIntensity, Mathf.Lerp(0.55f, 1.0f, telemetry.ClaustrophobiaLevel)),
                0.0f,
                1.0f);
        }
        if (_musicManager is null || !GodotObject.IsInstanceValid(_musicManager))
            _musicManager = GetTree().GetFirstNodeInGroup("MusicManagers") as MusicManager;
        _musicManager?.SetHorrorIntensity(HorrorIntensity);
    }

    public void OnHorrorLevelChanged(HorrorLevel level, float intensity)
    {
        ValidateHorrorIntensity(intensity);
        CurrentHorror = level;
        HorrorIntensity = intensity;
        _musicManager ??= GetTree().GetFirstNodeInGroup("MusicManagers") as MusicManager;
        _musicManager?.SetHorrorIntensity(intensity);
        GD.Print($"[{AgentName}] Horror mix target: {level} ({intensity:0.00}).");
    }

    public void ShutdownSynapse()
    {
        CurrentTension = 0.0f;
        HorrorIntensity = 0.0f;
        _musicManager?.SetHorrorIntensity(0.0f);
        _musicManager = null;
    }

    private static void ValidateHorrorIntensity(float intensity)
    {
        if (!float.IsFinite(intensity) || intensity is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(intensity));
    }
}
