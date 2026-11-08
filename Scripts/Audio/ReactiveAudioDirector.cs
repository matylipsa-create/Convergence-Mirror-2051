using System;
using ConquerOfDarkness;
using Convergence.Core;
using Godot;

namespace Convergence.Audio;

[GlobalClass]
public partial class ReactiveAudioDirector : Node, ISynapseAgent
{
    public string AgentName => "Reactive_Audio_Director";
    public AgentBias Bias => AgentBias.Immersion;
    public bool IsActive { get; set; } = true;

    private MusicManager? _musicManager;

    public void InitializeSynapse()
    {
        Node? manager = GetTree().GetFirstNodeInGroup("MusicManagers");
        _musicManager = manager as MusicManager
            ?? throw new InvalidOperationException("Reactive audio requires an active MusicManager.");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        if (_musicManager is null || !GodotObject.IsInstanceValid(_musicManager))
            throw new InvalidOperationException("The reactive audio MusicManager is no longer available.");

        _musicManager.SetReactiveTension(telemetry.CurrentTensionLevel);
    }

    public void ShutdownSynapse()
    {
        _musicManager = null;
    }
}
