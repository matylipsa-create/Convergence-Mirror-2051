using Godot;
using Convergence.Core;

namespace Convergence.Binders;

public partial class RestProtocolAgent : Node, ISynapseAgent
{
	private const float TwoHoursInSeconds = 7200.0f;

	private float _sessionTimeSeconds;
	private bool _hasNotified;

	public string AgentName => "Rest_Protocol_Synapse";
	public AgentBias Bias => AgentBias.Caregiver;
	public bool IsActive { get; set; } = true;

	public void InitializeSynapse()
	{
		GD.Print($"[{AgentName}] Inicializado. Monitoreando tiempo de sesión.");
	}

	public void SynapseProcess(double delta, GlobalTelemetry telemetry)
	{
		_sessionTimeSeconds += (float)delta;
		if (_sessionTimeSeconds >= TwoHoursInSeconds && !_hasNotified)
		{
			_hasNotified = true;
			GD.Print($"[{AgentName}] SUSURRO DE AEGIS: 'Portador, tu biología requiere mantenimiento. Descansa.'");
		}
	}

	public void ShutdownSynapse()
	{
		GD.Print($"[{AgentName}] Desconectado.");
	}
}
