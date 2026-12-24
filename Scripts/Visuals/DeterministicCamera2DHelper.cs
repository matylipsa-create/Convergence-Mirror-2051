using System;
using Godot;

namespace ConquerOfDarkness;

public partial class DeterministicCamera2DHelper : Node
{
	private const int MaximumHitStopTicks = 120;
	private const float TraumaQuantizationScale = 1.0f / 255.0f;

	private Camera2D? _camera;
	private Node2D? _target;
	private Vector2 _previousTargetPosition;
	private Vector2 _lookAheadOffset;
	private ulong _fixedTick;
	private int _traumaQ;
	private int _hitStopTicksRemaining;
	private bool _hasPreviousTargetPosition;

	[Export]
	public Camera2D? Camera { get; set; }

	[Export]
	public Node2D? FollowTarget { get; set; }

	[Export(PropertyHint.Range, "0.0,1.0,0.01")]
	public float LookAheadSeconds { get; set; } = 0.16f;

	[Export(PropertyHint.Range, "0.1,30.0,0.1")]
	public float LookAheadDamping { get; set; } = 9.0f;

	[Export(PropertyHint.Range, "0.0,256.0,1.0")]
	public float MaximumLookAheadPixels { get; set; } = 48.0f;

	[Export(PropertyHint.Range, "0.0,64.0,0.5")]
	public float MaximumTraumaOffsetPixels { get; set; } = 8.0f;

	[Export(PropertyHint.Range, "0,255,1")]
	public int TraumaDecayPerTick { get; set; } = 5;

	public int TraumaQ => _traumaQ;
	public int HitStopTicksRemaining => _hitStopTicksRemaining;

	public override void _Ready()
	{
		if (Camera is null || FollowTarget is null)
			throw new InvalidOperationException("DeterministicCamera2DHelper requires a Camera2D and a follow target.");
		if (!float.IsFinite(LookAheadSeconds) || LookAheadSeconds < 0.0f ||
			!float.IsFinite(LookAheadDamping) || LookAheadDamping <= 0.0f ||
			!float.IsFinite(MaximumLookAheadPixels) || MaximumLookAheadPixels < 0.0f ||
			!float.IsFinite(MaximumTraumaOffsetPixels) || MaximumTraumaOffsetPixels < 0.0f ||
			TraumaDecayPerTick is < 0 or > byte.MaxValue)
		{
			throw new InvalidOperationException("DeterministicCamera2DHelper export values are invalid.");
		}

		_camera = Camera;
		_target = FollowTarget;
		_previousTargetPosition = _target.GlobalPosition;
		_hasPreviousTargetPosition = true;
	}

	public void SetTraumaQ(int traumaQ)
	{
		if (traumaQ is < 0 or > byte.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(traumaQ));
		_traumaQ = traumaQ;
	}

	public void AddTraumaQ(int traumaQ)
	{
		if (traumaQ is < 0 or > byte.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(traumaQ));
		_traumaQ = Math.Min(byte.MaxValue, _traumaQ + traumaQ);
	}

	public void TriggerHitStop(int fixedTicks)
	{
		if (fixedTicks is < 0 or > MaximumHitStopTicks)
			throw new ArgumentOutOfRangeException(nameof(fixedTicks));
		_hitStopTicksRemaining = Math.Max(_hitStopTicksRemaining, fixedTicks);
	}

	public override void _PhysicsProcess(double delta)
	{
		if (_camera is null || _target is null ||
			!GodotObject.IsInstanceValid(_camera) ||
			!GodotObject.IsInstanceValid(_target))
		{
			return;
		}

		Vector2 targetPosition = _target.GlobalPosition;
		if (_hitStopTicksRemaining > 0)
		{
			_hitStopTicksRemaining--;
			_previousTargetPosition = targetPosition;
			_hasPreviousTargetPosition = true;
			return;
		}

		float step = (float)delta;
		if (step <= 0.0f)
			return;

		if (!_hasPreviousTargetPosition)
		{
			_previousTargetPosition = targetPosition;
			_hasPreviousTargetPosition = true;
		}

		Vector2 targetVelocity = (targetPosition - _previousTargetPosition) / step;
		_previousTargetPosition = targetPosition;
		Vector2 desiredLookAhead = targetVelocity * LookAheadSeconds;
		float maxLookAheadSquared = MaximumLookAheadPixels * MaximumLookAheadPixels;
		if (desiredLookAhead.LengthSquared() > maxLookAheadSquared)
			desiredLookAhead = desiredLookAhead.Normalized() * MaximumLookAheadPixels;

		float damping = 1.0f - Mathf.Exp(-LookAheadDamping * step);
		_lookAheadOffset = _lookAheadOffset.Lerp(desiredLookAhead, damping);

		float trauma = _traumaQ * TraumaQuantizationScale;
		float traumaAmplitude = trauma * trauma * MaximumTraumaOffsetPixels;
		_fixedTick++;
		float phase = (float)(_fixedTick & 0xFFFF) * 0.61803398875f;
		Vector2 traumaOffset = new Vector2(
			Mathf.Sin(phase * 12.9898f),
			Mathf.Cos(phase * 7.233f)) * traumaAmplitude;
		_camera.GlobalPosition = targetPosition + _lookAheadOffset + traumaOffset;
		_traumaQ = Math.Max(0, _traumaQ - TraumaDecayPerTick);
	}
}
