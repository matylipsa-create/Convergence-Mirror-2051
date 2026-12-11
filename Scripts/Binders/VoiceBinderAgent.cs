using System;
using Godot;
#if VOICE_TRANSCRIPTION
using Vosk;
#endif
using Convergence.Core;

namespace Convergence.Binders;

public enum VoiceSfxBranch : byte
{
	None,
	C,
	D,
	F
}

public enum VoiceSfxRule : byte
{
	None,
	CaptureUnavailableFallback,
	HorrorEscalation,
	ConcernedIntentResponse,
	BiasDominance,
	NeutralBaseline
}

public readonly record struct VoiceSfxBiasSnapshot(
	long BranchCA,
	long BranchCB,
	long BranchDA,
	long BranchDB,
	long BranchFA,
	long BranchFB);

public readonly record struct VoiceSfxDecision(
	bool HasVoiceIntent,
	bool IsConcernedIntent,
	bool IsHorrorElevated,
	bool IsCaptureAvailable,
	bool IsBiasThresholdMet,
	VoiceSfxBranch SelectedBranch,
	VoiceSfxRule AppliedRule,
	VoiceSfxBranch BiasWinner,
	double BiasShare,
	double BiasMargin);

public static class VoiceSfxRules
{
	public const double BiasThreshold = 0.60;
	public const float HorrorIntensityThreshold = 0.60f;

	public static VoiceSfxDecision Evaluate(
		HorrorLevel horror,
		float horrorIntensity,
		string? intent,
		bool isCaptureAvailable,
		in VoiceSfxBiasSnapshot bias)
	{
		if (!Enum.IsDefined(typeof(HorrorLevel), horror))
			throw new ArgumentOutOfRangeException(nameof(horror));
		if (!float.IsFinite(horrorIntensity) || horrorIntensity is < 0.0f or > 1.0f)
			throw new ArgumentOutOfRangeException(nameof(horrorIntensity));
		ValidateBias(bias);

		bool hasVoiceIntent = !string.IsNullOrWhiteSpace(intent);
		bool isConcernedIntent = IsConcernedIntent(intent);
		bool isHorrorElevated =
			horror is HorrorLevel.Dread or HorrorLevel.Terror ||
			horrorIntensity >= HorrorIntensityThreshold;

		BiasScore winner = default;
		SelectGreaterMargin(
			GetBias(bias.BranchCA, bias.BranchCB, VoiceSfxBranch.C),
			ref winner);
		SelectGreaterMargin(
			GetBias(bias.BranchDA, bias.BranchDB, VoiceSfxBranch.D),
			ref winner);
		SelectGreaterMargin(
			GetBias(bias.BranchFA, bias.BranchFB, VoiceSfxBranch.F),
			ref winner);

		VoiceSfxBranch branch;
		VoiceSfxRule rule;
		if (!isCaptureAvailable && !hasVoiceIntent)
		{
			branch = VoiceSfxBranch.C;
			rule = VoiceSfxRule.CaptureUnavailableFallback;
		}
		else if (isHorrorElevated)
		{
			branch = VoiceSfxBranch.F;
			rule = VoiceSfxRule.HorrorEscalation;
		}
		else if (isConcernedIntent)
		{
			branch = VoiceSfxBranch.D;
			rule = VoiceSfxRule.ConcernedIntentResponse;
		}
		else if (winner.IsQualified)
		{
			branch = winner.Branch;
			rule = VoiceSfxRule.BiasDominance;
		}
		else
		{
			branch = VoiceSfxBranch.C;
			rule = VoiceSfxRule.NeutralBaseline;
		}

		bool biasThresholdMet = winner.IsQualified;
		return new VoiceSfxDecision(
			hasVoiceIntent,
			isConcernedIntent,
			isHorrorElevated,
			isCaptureAvailable,
			biasThresholdMet,
			branch,
			rule,
			biasThresholdMet ? winner.Branch : VoiceSfxBranch.None,
			biasThresholdMet ? winner.Share : 0.0,
			biasThresholdMet ? winner.Margin : double.NegativeInfinity);
	}

	public static bool IsConcernedIntent(string? intent)
	{
		return !string.IsNullOrEmpty(intent) &&
			(intent.Contains("miedo", StringComparison.OrdinalIgnoreCase) ||
			 intent.Contains("frustración", StringComparison.OrdinalIgnoreCase) ||
			 intent.Contains("ayuda", StringComparison.OrdinalIgnoreCase) ||
			 intent.Contains("fear", StringComparison.OrdinalIgnoreCase) ||
			 intent.Contains("help", StringComparison.OrdinalIgnoreCase));
	}

	private static void ValidateBias(in VoiceSfxBiasSnapshot bias)
	{
		if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
			bias.BranchDA < 0 || bias.BranchDB < 0 ||
			bias.BranchFA < 0 || bias.BranchFB < 0)
		{
			throw new ArgumentOutOfRangeException(nameof(bias));
		}
	}

	private static BiasScore GetBias(long a, long b, VoiceSfxBranch branch)
	{
		double total = (double)a + b;
		if (total == 0.0)
			return default;

		double share = a / total;
		double margin = share - BiasThreshold;
		return new BiasScore(branch, share, margin, margin >= 0.0);
	}

	private static void SelectGreaterMargin(BiasScore candidate, ref BiasScore winner)
	{
		if (candidate.IsQualified &&
			(!winner.IsQualified || candidate.Margin > winner.Margin))
		{
			winner = candidate;
		}
	}

	private readonly record struct BiasScore(
		VoiceSfxBranch Branch,
		double Share,
		double Margin,
		bool IsQualified);
}

public partial class VoiceBinderAgent : Node, ISynapseAgent
{
	// Transcription diagnosis (this build): there is NO speech-to-text in the
	// repo. VoiceSfxRules consumes an intent string that nothing produces
	// from audio (LatestVoiceIntent stays empty), and SynapseProcess only
	// drains the capture buffer. Real offline STT would require: (1) a model
	// — Vosk small ES/EN (~40-50 MB) too heavy for the 32 MB VRAM budget and
	// risky on the Celeron 1037U/Boost60; (2) a grammar of the ~5 intents the
	// rules actually care about (miedo/frustración/ayuda/fear/help) which
	// shrinks the recognizer massively; (3) feeding AudioEffectCapture frames
	// into it off the hot loop. Until that decision lands, keep capture
	// draining only and the deterministic intent rules as the sole consumer.
#if VOICE_TRANSCRIPTION
	private Model? _speechModel;
	private KaldiRecognizer? _speechRecognizer;
	private bool _speechReady;
	private string _latestTranscript = string.Empty;
#endif

	private readonly long[] _biasA = new long[3];
	private readonly long[] _biasB = new long[3];
	private AudioEffectCapture? _captureEffect;
	private string _lastObservedIntent = string.Empty;
	private string _lastReportedConcernedIntent = string.Empty;

	public string AgentName => "Voice_Binder_Synapse";
	public AgentBias Bias => AgentBias.Immersion;
	public bool IsActive { get; set; } = true;
	public HorrorLevel CurrentHorror { get; private set; } = HorrorLevel.Calm;
	public float HorrorIntensity { get; private set; }
	public VoiceSfxDecision CurrentDecision { get; private set; }
	public VoiceSfxBiasSnapshot BiasSnapshot => new(
		_biasA[0],
		_biasB[0],
		_biasA[1],
		_biasB[1],
		_biasA[2],
		_biasB[2]);
	public bool IsCaptureAvailable =>
		_captureEffect is not null && GodotObject.IsInstanceValid(_captureEffect);

	public void InitializeSynapse()
	{
		CurrentHorror = HorrorLevel.Calm;
		HorrorIntensity = 0.0f;
		_lastObservedIntent = string.Empty;
		_lastReportedConcernedIntent = string.Empty;
		Array.Clear(_biasA);
		Array.Clear(_biasB);

		_captureEffect = FindCaptureEffect();
		if (_captureEffect is null)
		{
			int microphoneBusIndex = AudioServer.GetBusIndex("Microphone");
			if (microphoneBusIndex < 0)
			{
				GD.PushWarning($"[{AgentName}] No existe el bus de audio 'Microphone'; captura desactivada.");
			}
			else
			{
				GD.PushWarning($"[{AgentName}] El bus 'Microphone' no tiene un AudioEffectCapture.");
			}
		}
		else
		{
			GD.Print($"[{AgentName}] Inicializado. Ingesta de voz preparada.");
		}

		CurrentDecision = EvaluateCurrentDecision(string.Empty);
	}

	public void SynapseProcess(double delta, GlobalTelemetry telemetry)
	{
		HorrorIntensity = SanitizeIntensity(telemetry.HorrorIntensity);
		string intent = telemetry.LatestVoiceIntent ?? string.Empty;
		CurrentDecision = EvaluateCurrentDecision(intent);

		if (!string.Equals(intent, _lastObservedIntent, StringComparison.OrdinalIgnoreCase))
		{
			RecordContextBiasSample(CurrentDecision);
			_lastObservedIntent = intent;
			CurrentDecision = EvaluateCurrentDecision(intent);
		}

		if (CurrentDecision.IsConcernedIntent &&
			!string.Equals(intent, _lastReportedConcernedIntent, StringComparison.OrdinalIgnoreCase))
		{
			GD.Print($"[VoiceBinder] Concerned voice intent detected during {CurrentHorror}.");
		}
		_lastReportedConcernedIntent = CurrentDecision.IsConcernedIntent ? intent : string.Empty;

		AudioEffectCapture? captureEffect = ValidCaptureEffect;
		if (captureEffect is not null && captureEffect.GetFramesAvailable() > 0)
		{
#if VOICE_TRANSCRIPTION
			if (_speechReady && _speechRecognizer is not null)
			{
				// ConvertStereoToMono keeps the recognizer input at 16 kHz
				// mono; in the default build the buffer is simply drained.
				AudioStreamWav buffer = captureEffect.GetBuffer(captureEffect.GetFramesAvailable());
				if (buffer.Format == AudioStreamWav.FormatEnum.Format16Bits)
				{
					ReadOnlySpan<byte> pcm = buffer.Data.AsSpan();
					if (_speechRecognizer.AcceptWaveform(pcm.ToArray(), 16000) &&
						!string.IsNullOrWhiteSpace(_speechRecognizer.Result()))
					{
						_latestTranscript = _speechRecognizer.Result()!;
						GD.Print($"[{AgentName}] Transcript: {_latestTranscript}");
					}
				}
			}
			else
#endif
			captureEffect.ClearBuffer();
		}
	}

	public void OnHorrorLevelChanged(HorrorLevel level, float intensity)
	{
		if (!Enum.IsDefined(typeof(HorrorLevel), level))
			throw new ArgumentOutOfRangeException(nameof(level));
		if (!float.IsFinite(intensity) || intensity is < 0.0f or > 1.0f)
			throw new ArgumentOutOfRangeException(nameof(intensity));

		CurrentHorror = level;
		HorrorIntensity = intensity;
		CurrentDecision = EvaluateCurrentDecision(_lastObservedIntent);
		GD.Print($"[{AgentName}] Voice context updated: {level} ({intensity:0.00}).");
	}

	public void ShutdownSynapse()
	{
#if VOICE_TRANSCRIPTION
		_speechRecognizer?.Dispose();
		_speechRecognizer = null;
		_speechModel?.Dispose();
		_speechModel = null;
		_speechReady = false;
		_latestTranscript = string.Empty;
#endif
		_captureEffect = null;
		CurrentHorror = HorrorLevel.Calm;
		HorrorIntensity = 0.0f;
		_lastObservedIntent = string.Empty;
		_lastReportedConcernedIntent = string.Empty;
		Array.Clear(_biasA);
		Array.Clear(_biasB);
		CurrentDecision = default;
	}

	private AudioEffectCapture? ValidCaptureEffect =>
		_captureEffect is not null && GodotObject.IsInstanceValid(_captureEffect)
			? _captureEffect
			: null;

	private static AudioEffectCapture? FindCaptureEffect()
	{
		int microphoneBusIndex = AudioServer.GetBusIndex("Microphone");
		if (microphoneBusIndex < 0)
			return null;

		for (int effectIndex = 0;
			 effectIndex < AudioServer.GetBusEffectCount(microphoneBusIndex);
			 effectIndex++)
		{
			if (AudioServer.GetBusEffect(microphoneBusIndex, effectIndex) is AudioEffectCapture captureEffect)
				return captureEffect;
		}

		return null;
	}

	private VoiceSfxDecision EvaluateCurrentDecision(string? intent)
	{
		VoiceSfxBiasSnapshot bias = BiasSnapshot;
		return VoiceSfxRules.Evaluate(
			CurrentHorror,
			HorrorIntensity,
			intent,
			IsCaptureAvailable,
			in bias);
	}

	private void RecordContextBiasSample(VoiceSfxDecision decision)
	{
		VoiceSfxBranch preferredBranch = !decision.IsCaptureAvailable && !decision.HasVoiceIntent
			? VoiceSfxBranch.C
			: decision.IsHorrorElevated
				? VoiceSfxBranch.F
				: decision.IsConcernedIntent
					? VoiceSfxBranch.D
					: VoiceSfxBranch.C;

		for (int branchIndex = 0; branchIndex < _biasA.Length; branchIndex++)
		{
			long[] counts = branchIndex == (int)preferredBranch - 1 ? _biasA : _biasB;
			if (counts[branchIndex] < long.MaxValue)
				counts[branchIndex]++;
		}
	}

	private static float SanitizeIntensity(float intensity) =>
		float.IsFinite(intensity) ? Mathf.Clamp(intensity, 0.0f, 1.0f) : 0.0f;
}
