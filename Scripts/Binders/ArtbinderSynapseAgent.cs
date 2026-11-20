using System;
using ConquerOfDarkness;
using Godot;
using Convergence.Core;

namespace Convergence.Binders;

public partial class ArtbinderSynapseAgent : Node, ISynapseAgent
{
	private const float FpsCheckInterval = 1.0f;
	private const int LowFpsThreshold = 60;

	private float _lowFpsThreshold = LowFpsThreshold;
	private float _fpsCheckTimer;
	private float _visualUpdateTimer;
	private bool _wasTensionHigh;
	private bool _wasBelowLowFpsThreshold;
	private PlayerController? _player;

	public string AgentName => "Artbinder_Synapse";
	public AgentBias Bias => AgentBias.Immersion;
	public bool IsActive { get; set; } = true;
	public int CurrentFps { get; private set; }
	public HorrorLevel CurrentHorror { get; private set; } = HorrorLevel.Calm;
	public float HorrorIntensity { get; private set; }

	public void InitializeSynapse()
	{
		GD.Print($"[{AgentName}] Inicializado. Monitoreando FPS.");
	}

	public void SynapseProcess(double delta, GlobalTelemetry telemetry)
	{
		HorrorIntensity = Mathf.Clamp(telemetry.HorrorIntensity, 0.0f, 1.0f);
		_visualUpdateTimer -= (float)delta;
		if (_visualUpdateTimer <= 0.0f)
		{
			_visualUpdateTimer = 0.2f;
			if (_player is null || !GodotObject.IsInstanceValid(_player))
				_player = GetTree().GetFirstNodeInGroup("Player") as PlayerController;
			_player?.SetHorrorVisualJitter(HorrorIntensity);
		}

		bool isTensionHigh = telemetry.CurrentTensionLevel > 0.7f;
		if (isTensionHigh && !_wasTensionHigh)
		{
			GD.Print("[Artbinder] Tensión alta. Trazos de tinta agresivos.");
		}
		_wasTensionHigh = isTensionHigh;

		_fpsCheckTimer += (float)delta;
		if (_fpsCheckTimer < FpsCheckInterval)
		{
			return;
		}

		_fpsCheckTimer %= FpsCheckInterval;
		CurrentFps = (int)Engine.GetFramesPerSecond();
		bool belowLowFpsThreshold = CurrentFps < _lowFpsThreshold;
		if (belowLowFpsThreshold && !_wasBelowLowFpsThreshold)
		{
			GD.Print($"[Artbinder] FPS {CurrentFps} dropped below performance threshold {_lowFpsThreshold:F0}.");
		}
		else if (!belowLowFpsThreshold && _wasBelowLowFpsThreshold)
		{
			GD.Print($"[Artbinder] FPS recovered to {CurrentFps}.");
		}

		_wasBelowLowFpsThreshold = belowLowFpsThreshold;
	}

	public void SetLowFpsThreshold(float lowFpsThreshold)
	{
		if (lowFpsThreshold <= 0.0f)
		{
			lowFpsThreshold = LowFpsThreshold;
		}

		_lowFpsThreshold = lowFpsThreshold;
	}

	public void OnHorrorLevelChanged(HorrorLevel level, float intensity)
	{
		if (!float.IsFinite(intensity) || intensity is < 0.0f or > 1.0f)
			throw new ArgumentOutOfRangeException(nameof(intensity));

		CurrentHorror = level;
		HorrorIntensity = intensity;
		GD.Print($"[Artbinder] Visual instability target: {level} ({intensity:0.00}).");
	}

	public void ShutdownSynapse()
	{
		_player?.SetHorrorVisualJitter(0.0f);
		_player = null;
		HorrorIntensity = 0.0f;
	}
}
