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
    private ColorRect? _hitOverlay;
    private Vector3 _appliedRotationOffset;
    private Vector3 _appliedPositionOffset;
    private Vector3 _recoilVelocity;
    private Vector3 _currentShake;
    private float _hitPulse;
    private float _impactCharge;
    private float _flashStrength;
    private bool _dispatchingMicroHitstop;
    private bool _ownsTreePause;
    private Timer? _hitstopTimer;

    public override void _Ready()
    {
        _camera = GetViewport()?.GetCamera3D();
        if (_camera is null && CameraAnchor is not null)
        {
            _camera = CameraAnchor as Camera3D;
        }

        if (GetParent() is CanvasLayer canvasLayer)
            _hitOverlay = canvasLayer.GetNodeOrNull<ColorRect>("HitOverlay");
        _hitstopTimer = new Timer
        {
            Name = "HitstopTimer",
            OneShot = true,
            ProcessMode = ProcessModeEnum.Always
        };
        _hitstopTimer.Timeout += ReleaseHitstop;
        AddChild(_hitstopTimer);
        MicroHitstopRequested -= ApplyRequestedMicroHitstop;
        MicroHitstopRequested += ApplyRequestedMicroHitstop;
    }

    public void SetCameraAnchor(Camera3D camera)
    {
        ArgumentNullException.ThrowIfNull(camera);
        if (_camera == camera)
            return;

        RestoreCameraOffsets();
        CameraAnchor = camera;
        _camera = camera;
    }

    public override void _ExitTree()
    {
        MicroHitstopRequested -= ApplyRequestedMicroHitstop;
        if (_hitstopTimer is not null && GodotObject.IsInstanceValid(_hitstopTimer))
        {
            _hitstopTimer.Timeout -= ReleaseHitstop;
            _hitstopTimer.Stop();
        }
        if (_ownsTreePause && GodotObject.IsInstanceValid(this))
            GetTree().Paused = false;
        _ownsTreePause = false;
        RestoreCameraOffsets();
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

    public void TriggerFailedParryPenalty(float durationSeconds = 0.25f)
    {
        float clampedDuration = Mathf.Clamp(durationSeconds, 0.01f, 0.25f);
        TriggerHitPulse(0.45f + clampedDuration * 0.2f);
        TriggerMuzzleRecoil(0.2f, Vector3.Left);
    }

    public void TriggerLastHitFeedback()
    {
        TriggerHitPulse(1.0f);
        TriggerParryMicroHitstop(0.05f, Vector3.Back, 0.45f);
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
        if (_dispatchingMicroHitstop || (_hitstopTimer?.TimeLeft ?? 0.0) > 0.0)
            return;

        float clampedDuration = Mathf.Clamp(durationSeconds, 0.01f, 0.08f);
        TriggerMuzzleRecoil(recoilIntensity, recoilAxis);
        _dispatchingMicroHitstop = true;
        try
        {
            MicroHitstopRequested?.Invoke(clampedDuration);
        }
        finally
        {
            _dispatchingMicroHitstop = false;
        }
    }

    private void ApplyRequestedMicroHitstop(float durationSeconds)
    {
        SceneTree tree = GetTree();
        if (!tree.Paused)
        {
            tree.Paused = true;
            _ownsTreePause = true;
        }

        (_hitstopTimer
            ?? throw new InvalidOperationException("Hitstop timer is not initialized."))
            .Start(Mathf.Clamp(durationSeconds, 0.01f, 0.08f));
    }

    private void ReleaseHitstop()
    {
        if (!_ownsTreePause)
            return;

        _ownsTreePause = false;
        GetTree().Paused = false;
    }

    public override void _Process(double delta)
    {
        float step = (float)delta;
        if ((_hitstopTimer?.TimeLeft ?? 0.0) > 0.0)
            return;

        _recoilVelocity = _recoilVelocity.Lerp(Vector3.Zero, 0.11f + step * 2.0f);
        _currentShake = _currentShake.Lerp(Vector3.Zero, 0.14f + step * 3.0f);
        if (_recoilVelocity.LengthSquared() < 1e-8f)
            _recoilVelocity = Vector3.Zero;
        if (_currentShake.LengthSquared() < 1e-8f)
            _currentShake = Vector3.Zero;
        _hitPulse = Mathf.Clamp(_hitPulse - step * 0.9f, 0.0f, 1.5f);
        _impactCharge = Mathf.Clamp(_impactCharge - step * 0.75f, 0.0f, 2.5f);
        _flashStrength = Mathf.Clamp(_flashStrength - step * 1.2f, 0.0f, 1.0f);

        ApplyCameraOffsets(
            _currentShake * (0.25f + _impactCharge * 0.35f),
            _recoilVelocity * (0.08f + _hitPulse * 0.12f));
        UpdateViewFeedback();
    }

    private void UpdateViewFeedback()
    {
        if (_hitOverlay is not null)
        {
            float alpha = Mathf.Clamp(_hitPulse * 0.7f + _impactCharge * 0.2f, 0.0f, 1.0f);
            _hitOverlay.Modulate = FlashColor with { A = alpha };
        }
    }

    private void ApplyCameraOffsets(Vector3 rotationOffset, Vector3 positionOffset)
    {
        if (_camera is null)
        {
            _appliedRotationOffset = Vector3.Zero;
            _appliedPositionOffset = Vector3.Zero;
            return;
        }

        Vector3 baseRotation = _camera.Rotation - _appliedRotationOffset;
        Vector3 basePosition = _camera.Position - _appliedPositionOffset;
        _appliedRotationOffset = rotationOffset;
        _appliedPositionOffset = positionOffset;
        _camera.Rotation = baseRotation + _appliedRotationOffset;
        _camera.Position = basePosition + _appliedPositionOffset;
    }

    private void RestoreCameraOffsets()
    {
        if (_camera is not null)
        {
            _camera.Rotation -= _appliedRotationOffset;
            _camera.Position -= _appliedPositionOffset;
        }

        _appliedRotationOffset = Vector3.Zero;
        _appliedPositionOffset = Vector3.Zero;
    }
}
