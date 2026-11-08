using Godot;
using Convergence.Core;

namespace Convergence.Binders;

public partial class MusicSfXBinderAgent : Node, ISynapseAgent
{
    public string AgentName => "Music_SFX_Synapse";
    public AgentBias Bias => AgentBias.Immersion;
    public bool IsActive { get; set; } = true;
    public float CurrentTension { get; private set; }

    public void InitializeSynapse()
    {
        CurrentTension = 0.0f;
        GD.Print($"[{AgentName}] Música adaptativa lista.");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        CurrentTension = Mathf.Clamp(telemetry.CurrentTensionLevel, 0.0f, 1.0f);
    }

    public void ShutdownSynapse()
    {
        CurrentTension = 0.0f;
    }
}
