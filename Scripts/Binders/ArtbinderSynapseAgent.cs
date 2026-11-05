using Godot;
using Convergence.Core;

namespace Convergence.Binders;

public partial class ArtbinderSynapseAgent : Node, ISynapseAgent
{
	private const float FpsCheckInterval = 1.0f;
	private const int LowFpsThreshold = 60;

	private float _fpsCheckTimer;

	public string AgentName => "Artbinder_Synapse";
	public AgentBias Bias => AgentBias.Performance;
	public bool IsActive { get; set; } = true;
	public int CurrentFps { get; private set; }

	public void InitializeSynapse()
	{
		GD.Print($"[{AgentName}] Inicializado. Monitoreando FPS.");
	}

	public void SynapseProcess(double delta, GlobalTelemetry telemetry)
	{
		_fpsCheckTimer += (float)delta;
		if (_fpsCheckTimer < FpsCheckInterval)
		{
			return;
		}

		_fpsCheckTimer %= FpsCheckInterval;
		CurrentFps = (int)Engine.GetFramesPerSecond();
		if (CurrentFps < LowFpsThreshold)
		{
			// Performance policy can adjust visual quality when it is implemented.
		}
	}

	public void ShutdownSynapse()
	{
	}
}
