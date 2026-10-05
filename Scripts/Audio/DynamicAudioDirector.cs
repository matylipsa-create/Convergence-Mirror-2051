using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum AudioIntensityProfile
{
    Calm,
    Tense,
    Assault,
    Critical
}

public sealed class AudioBusState
{
    public string Name { get; set; } = string.Empty;
    public float TargetVolumeDb { get; set; }
    public float CurrentVolumeDb { get; set; }
    public float Weight { get; set; }
}

public partial class DynamicAudioDirector : Node
{
    private readonly Dictionary<AudioIntensityProfile, float> _intensityLevels = new()
    {
        [AudioIntensityProfile.Calm] = 0.15f,
        [AudioIntensityProfile.Tense] = 0.5f,
        [AudioIntensityProfile.Assault] = 0.8f,
        [AudioIntensityProfile.Critical] = 1.0f
    };

    private readonly Dictionary<string, AudioBusState> _buses = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Music"] = new() { Name = "Music", TargetVolumeDb = -8.0f, CurrentVolumeDb = -8.0f, Weight = 1.0f },
        ["Ambience"] = new() { Name = "Ambience", TargetVolumeDb = -12.0f, CurrentVolumeDb = -12.0f, Weight = 0.7f },
        ["Combat"] = new() { Name = "Combat", TargetVolumeDb = -18.0f, CurrentVolumeDb = -18.0f, Weight = 1.0f },
        ["Threat"] = new() { Name = "Threat", TargetVolumeDb = -24.0f, CurrentVolumeDb = -24.0f, Weight = 1.3f }
    };

    [Export]
    public float UpdateRate { get; set; } = 0.1f;

    [Export]
    public bool Enabled { get; set; } = true;

    private float _accumulatedTime;
    private AudioIntensityProfile _profile = AudioIntensityProfile.Calm;

    public override void _Ready()
    {
        ApplyProfile(_profile);
    }

    public override void _Process(double delta)
    {
        if (!Enabled)
        {
            return;
        }

        _accumulatedTime += (float)delta;
        if (_accumulatedTime < UpdateRate)
        {
            return;
        }

        _accumulatedTime = 0.0f;
        float tension = Orchestrator.Instance?.CrisisTension ?? 0.0f;
        float hordePressure = GetHordePressure();
        float aggression = Math.Max(tension, hordePressure);

        AudioIntensityProfile next = aggression switch
        {
            >= 0.9f => AudioIntensityProfile.Critical,
            >= 0.7f => AudioIntensityProfile.Assault,
            >= 0.35f => AudioIntensityProfile.Tense,
            _ => AudioIntensityProfile.Calm
        };

        if (next != _profile)
        {
            _profile = next;
            ApplyProfile(_profile);
        }

        foreach (AudioBusState bus in _buses.Values)
        {
            bus.CurrentVolumeDb = Mathf.Lerp(bus.CurrentVolumeDb, bus.TargetVolumeDb, 0.15f);
            AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(bus.Name), bus.CurrentVolumeDb);
        }
    }

    public void ApplyProfile(AudioIntensityProfile profile)
    {
        switch (profile)
        {
            case AudioIntensityProfile.Calm:
                ConfigureBus("Music", -12.0f, 1.0f);
                ConfigureBus("Ambience", -18.0f, 0.7f);
                ConfigureBus("Combat", -24.0f, 0.8f);
                ConfigureBus("Threat", -32.0f, 0.4f);
                break;
            case AudioIntensityProfile.Tense:
                ConfigureBus("Music", -8.0f, 1.2f);
                ConfigureBus("Ambience", -14.0f, 0.9f);
                ConfigureBus("Combat", -18.0f, 1.0f);
                ConfigureBus("Threat", -26.0f, 0.8f);
                break;
            case AudioIntensityProfile.Assault:
                ConfigureBus("Music", -5.0f, 1.4f);
                ConfigureBus("Ambience", -10.0f, 1.0f);
                ConfigureBus("Combat", -12.0f, 1.2f);
                ConfigureBus("Threat", -18.0f, 1.25f);
                break;
            case AudioIntensityProfile.Critical:
                ConfigureBus("Music", -2.5f, 1.7f);
                ConfigureBus("Ambience", -7.0f, 1.2f);
                ConfigureBus("Combat", -8.0f, 1.4f);
                ConfigureBus("Threat", -10.0f, 1.6f);
                break;
            default:
                break;
        }
    }

    public void ConfigureBus(string busName, float targetVolumeDb, float weight)
    {
        if (!_buses.TryGetValue(busName, out AudioBusState? bus))
        {
            bus = new AudioBusState { Name = busName, TargetVolumeDb = targetVolumeDb, Weight = weight };
            _buses[busName] = bus;
        }

        bus.TargetVolumeDb = targetVolumeDb;
        bus.Weight = weight;
        bus.CurrentVolumeDb = Mathf.Lerp(bus.CurrentVolumeDb, bus.TargetVolumeDb, 0.2f);
        AudioServer.SetBusVolumeDb(AudioServer.GetBusIndex(busName), bus.CurrentVolumeDb);
    }

    private float GetHordePressure()
    {
        if (Orchestrator.Instance is null)
        {
            return 0.0f;
        }

        return Orchestrator.Instance.Campaign is null ? 0.0f : Mathf.Clamp(
            Orchestrator.Instance.Campaign.EnemyAggression * 0.5f +
            Orchestrator.Instance.Campaign.ResourceScarcity * 0.3f +
            Orchestrator.Instance.Campaign.RegionalResistance * 0.2f,
            0.0f,
            1.0f);
    }
}
