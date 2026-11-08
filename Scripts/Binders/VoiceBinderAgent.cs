using System;
using Godot;
using Convergence.Core;

namespace Convergence.Binders;

public partial class VoiceBinderAgent : Node, ISynapseAgent
{
	private AudioEffectCapture? _captureEffect;
	private string _lastReportedConcernedIntent = string.Empty;

	public string AgentName => "Voice_Binder_Synapse";
	public AgentBias Bias => AgentBias.Immersion;
	public bool IsActive { get; set; } = true;
	public HorrorLevel CurrentHorror { get; private set; } = HorrorLevel.Calm;
	public float HorrorIntensity { get; private set; }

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
		HorrorIntensity = Mathf.Clamp(telemetry.HorrorIntensity, 0.0f, 1.0f);
		string intent = telemetry.LatestVoiceIntent;
		bool isConcernedIntent =
			intent.Contains("miedo", StringComparison.OrdinalIgnoreCase) ||
			intent.Contains("frustración", StringComparison.OrdinalIgnoreCase) ||
			intent.Contains("ayuda", StringComparison.OrdinalIgnoreCase) ||
			intent.Contains("fear", StringComparison.OrdinalIgnoreCase) ||
			intent.Contains("help", StringComparison.OrdinalIgnoreCase);
		if (isConcernedIntent && !string.Equals(
				intent,
				_lastReportedConcernedIntent,
				StringComparison.OrdinalIgnoreCase))
		{
			GD.Print($"[VoiceBinder] Concerned voice intent detected during {CurrentHorror}.");
		}

		_lastReportedConcernedIntent = isConcernedIntent ? intent : string.Empty;

		if (_captureEffect is not null && _captureEffect.GetFramesAvailable() > 0)
		{
			_captureEffect.ClearBuffer();
		}
	}

	public void OnHorrorLevelChanged(HorrorLevel level, float intensity)
	{
		if (!float.IsFinite(intensity) || intensity is < 0.0f or > 1.0f)
			throw new ArgumentOutOfRangeException(nameof(intensity));

		CurrentHorror = level;
		HorrorIntensity = intensity;
		GD.Print($"[{AgentName}] Voice context updated: {level} ({intensity:0.00}).");
	}

	public void ShutdownSynapse()
	{
		_captureEffect = null;
		HorrorIntensity = 0.0f;
	}
}
