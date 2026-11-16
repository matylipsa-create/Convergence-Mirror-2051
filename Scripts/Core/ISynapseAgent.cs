namespace Convergence.Core;

public enum AgentBias
{
    Performance,
    Immersion,
    Network,
    Gameplay,
    Caregiver
}

public interface ISynapseAgent
{
    string AgentName { get; }
    AgentBias Bias { get; }
    bool IsActive { get; set; }
    void InitializeSynapse();
    void SynapseProcess(double delta, GlobalTelemetry telemetry);
    void ShutdownSynapse();
}

public sealed class GlobalTelemetry
{
    public float CurrentTensionLevel { get; set; }
    public float HorrorIntensity { get; set; }
    public float ClaustrophobiaLevel { get; set; }
    public string LatestVoiceIntent { get; set; } = string.Empty;
    public int ActiveEnemies { get; set; }
    public float PlayerHealthPercentage { get; set; }
}
