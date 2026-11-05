using Godot;
using Convergence.Core;

namespace Convergence.Binders;

public partial class VoiceBinderAgent : Node, ISynapseAgent
{
	private AudioEffectCapture? _captureEffect;

	public string AgentName => "Voice_Binder_Synapse";
	public AgentBias Bias => AgentBias.Immersion;
	public bool IsActive { get; set; } = true;

	public void InitializeSynapse()
	{
		int microphoneBusIndex = AudioServer.GetBusIndex("Microphone");
		if (microphoneBusIndex < 0)
		{
			GD.PushWarning($"[{AgentName}] No existe el bus de audio 'Microphone'; captura desactivada.");
			return;
		}

		for (int effectIndex = 0; effectIndex < AudioServer.GetBusEffectCount(microphoneBusIndex); effectIndex++)
		{
			if (AudioServer.GetBusEffect(microphoneBusIndex, effectIndex) is AudioEffectCapture captureEffect)
			{
				_captureEffect = captureEffect;
				break;
			}
		}

		if (_captureEffect is null)
		{
			GD.PushWarning($"[{AgentName}] El bus 'Microphone' no tiene un AudioEffectCapture.");
			return;
		}

		GD.Print($"[{AgentName}] Inicializado. Ingesta de voz preparada.");
	}

	public void SynapseProcess(double delta, GlobalTelemetry telemetry)
	{
		if (_captureEffect is not null && _captureEffect.GetFramesAvailable() > 0)
		{
			_captureEffect.ClearBuffer();
		}
	}

	public void ShutdownSynapse()
	{
		_captureEffect = null;
	}
}
