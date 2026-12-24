using System;
using Godot;

namespace ConquerOfDarkness;

public partial class CombatFeedbackController : Node
{
    public event Action<float>? MicroHitstopRequested;

    [Export]
    public float ImpactMultiplier { get; set; } = 1.0f;

    [Export]
    public float RecoilIntensity { get; set; } = 1.0f;

    [Export]
    public float HitPulseStrength { get; set; } = 0.35f;

    [Export]
    public float ScreenShakeDecay { get; set; } = 6.0f;

    [Export]
    public Node3D? CameraAnchor { get; set; }

    [Export]
    public Color FlashColor { get; set; } = new(0.94f, 0.25f, 0.18f, 0.55f);

    private Camera3D? _camera;
    private Vector3 _recoilVelocity;
    private Vector3 _currentShake;
    private float _hitPulse;
    private float _impactCharge;
    private float _flashStrength;

    public override void _Ready()
    {
        _camera = GetViewport()?.GetCamera3D();
        if (_camera is null && CameraAnchor is not null)
        {
            _camera = CameraAnchor as Camera3D;
        }
    }

    public void TriggerImpact(Vector3 hitDirection, float force, float severity = 1.0f)
    {
        float effective = Mathf.Clamp(force * ImpactMultiplier, 0.0f, 6.0f);
        _impactCharge = Mathf.Clamp(_impactCharge + effective * severity, 0.0f, 2.5f);
        _hitPulse = Mathf.Clamp(_hitPulse + HitPulseStrength * severity, 0.0f, 1.2f);
        _recoilVelocity += hitDirection * (0.15f + effective * 0.08f);

        if (_camera is not null)
        {
            _currentShake += new Vector3(
                Mathf.Clamp(force * 0.02f, 0.0f, 0.25f),
                Mathf.Clamp(force * 0.015f, 0.0f, 0.20f),
                Mathf.Clamp(force * 0.01f, 0.0f, 0.15f));
        }
    }

    public void TriggerMuzzleRecoil(float intensity, Vector3 axis)
    {
        float strength = Mathf.Clamp(intensity * RecoilIntensity, 0.0f, 2.5f);
        _recoilVelocity += axis * strength;
    }

    public void TriggerHitPulse(float intensity)
    {
        _hitPulse = Mathf.Clamp(_hitPulse + intensity, 0.0f, 1.5f);
    }

    /// <summary>
    /// Requests caller-owned micro-hitstop/grace and applies camera recoil without changing parry timing.
    /// </summary>
    public void TriggerParryMicroHitstop(float durationSeconds, Vector3 recoilAxis, float recoilIntensity)
    {
        if (!float.IsFinite(durationSeconds) || durationSeconds <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        if (!float.IsFinite(recoilIntensity) || recoilIntensity < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(recoilIntensity));
        if (!float.IsFinite(recoilAxis.X) ||
            !float.IsFinite(recoilAxis.Y) ||
            !float.IsFinite(recoilAxis.Z))
            throw new ArgumentOutOfRangeException(nameof(recoilAxis));

        TriggerMuzzleRecoil(recoilIntensity, recoilAxis);
        MicroHitstopRequested?.Invoke(durationSeconds);
    }

    public override void _Process(double delta)
    {
        float step = (float)delta;
        _recoilVelocity = _recoilVelocity.Lerp(Vector3.Zero, 0.11f + step * 2.0f);
        _currentShake = _currentShake.Lerp(Vector3.Zero, 0.14f + step * 3.0f);
        _hitPulse = Mathf.Clamp(_hitPulse - step * 0.9f, 0.0f, 1.5f);
        _impactCharge = Mathf.Clamp(_impactCharge - step * 0.75f, 0.0f, 2.5f);
        _flashStrength = Mathf.Clamp(_flashStrength - step * 1.2f, 0.0f, 1.0f);

        if (_camera is not null)
        {
            Vector3 shake = _currentShake * (0.25f + _impactCharge * 0.35f);
            _camera.Rotation = new Vector3(
                _camera.Rotation.X + shake.X * step,
                _camera.Rotation.Y + shake.Y * step,
                _camera.Rotation.Z + shake.Z * step);
        }

        UpdateViewFeedback();
    }

    private void UpdateViewFeedback()
    {
        if (_camera is null)
        {
            return;
        }

        Vector3 recoilOffset = _recoilVelocity * (0.08f + _hitPulse * 0.12f);
        _camera.Position = _camera.Position.Lerp(_camera.Position + recoilOffset, 0.18f);

        if (GetParent() is CanvasLayer canvasLayer)
        {
            ColorRect? hitOverlay = canvasLayer.GetNodeOrNull<ColorRect>("HitOverlay");
            if (hitOverlay is not null)
            {
                float alpha = Mathf.Clamp(_hitPulse * 0.7f + _impactCharge * 0.2f, 0.0f, 1.0f);
                hitOverlay.Modulate = FlashColor with { A = alpha };
            }
        }
    }
}
