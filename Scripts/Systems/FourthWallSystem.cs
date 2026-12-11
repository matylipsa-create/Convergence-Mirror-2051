using Godot;

namespace ConquerOfDarkness;

public partial class FourthWallSystem : Node
{
    private const string BloodShaderPath = "res://Shaders/blood_overlay.gdshader";
    private const float MinimumHeartbeatInterval = 0.05f;

    [Signal]
    public delegate void HeartbeatEventHandler(float intensity);

    [Signal]
    public delegate void BloodSplatterEventHandler(Vector2 position, float amount);

    [Signal]
    public delegate void AudioDistortionEventHandler(float intensity);

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float HeartbeatThreshold { get; set; } = 0.7f;

    [Export(PropertyHint.Range, "0.1,4.0,0.1")]
    public float MaxHeartbeatRate { get; set; } = 2.0f;

    [Export(PropertyHint.Range, "0.01,1.0,0.01")]
    public float BloodFadePerSecond { get; set; } = 0.2f;

    private ColorRect? _bloodOverlay;
    private ShaderMaterial? _bloodMaterial;
    private PlayerController? _player;
    private float _lastHeartbeat;
    private float _currentIntensity;
    private float _bloodAmount;

    public float CurrentDangerLevel => _currentIntensity;
    public float BloodAmount => _bloodAmount;

    public override void _Ready()
    {
        HeartbeatThreshold = Mathf.Clamp(HeartbeatThreshold, 0.0f, 1.0f);
        MaxHeartbeatRate = Mathf.Max(MaxHeartbeatRate, 0.1f);
        BloodFadePerSecond = Mathf.Max(BloodFadePerSecond, 0.01f);

        Shader? shader = GD.Load<Shader>(BloodShaderPath);
        if (shader is null)
            throw new System.InvalidOperationException($"Could not load blood overlay shader at {BloodShaderPath}.");

        var layer = new CanvasLayer { Name = "FourthWallOverlay", Layer = 20 };
        _bloodOverlay = new ColorRect
        {
            Name = "BloodOverlay",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            Visible = false
        };
        _bloodMaterial = new ShaderMaterial { Shader = shader };
        _bloodOverlay.Material = _bloodMaterial;
        layer.AddChild(_bloodOverlay);
        AddChild(layer);
    }

    public override void _ExitTree()
    {
        if (_player is not null && !_player.IsTeardownStarted && GodotObject.IsInstanceValid(_player))
            _player.DamageTaken -= OnPlayerDamageTaken;
        _player = null;
    }

    public override void _Process(double delta)
    {
        TryConnectPlayer();
        UpdateDangerFromPlayer();

        float dt = (float)delta;
        if (_currentIntensity > HeartbeatThreshold)
        {
            _lastHeartbeat += dt;
            float interval = Mathf.Max(
                MinimumHeartbeatInterval,
                1.0f / (MaxHeartbeatRate * _currentIntensity));
            if (_lastHeartbeat >= interval)
            {
                _lastHeartbeat %= interval;
                EmitSignal(SignalName.Heartbeat, _currentIntensity);
                TriggerHapticFeedback(_currentIntensity);
            }
        }

        if (_bloodAmount > 0.0f && _bloodMaterial is not null)
        {
            _bloodAmount = Mathf.MoveToward(_bloodAmount, 0.0f, BloodFadePerSecond * dt);
            _bloodMaterial.SetShaderParameter("blood_amount", _bloodAmount);
            _bloodOverlay!.Visible = _bloodAmount > 0.001f;
        }
    }

    public void SetDangerLevel(float intensity)
    {
        if (!float.IsFinite(intensity))
            throw new System.ArgumentOutOfRangeException(nameof(intensity));

        _currentIntensity = Mathf.Clamp(intensity, 0.0f, 1.0f);
    }

    public void NotifyMutagenCast(float intensity = 0.35f)
    {
        if (!float.IsFinite(intensity))
            throw new System.ArgumentOutOfRangeException(nameof(intensity));

        float clampedIntensity = Mathf.Clamp(intensity, 0.0f, 1.0f);
        EmitSignal(SignalName.Heartbeat, clampedIntensity);
        TriggerHapticFeedback(clampedIntensity);
    }

    public void OnPlayerDamaged(float damage, Vector2 screenPosition)
    {
        if (!float.IsFinite(damage) || damage < 0.0f)
            throw new System.ArgumentOutOfRangeException(nameof(damage));
        if (!float.IsFinite(screenPosition.X) || !float.IsFinite(screenPosition.Y))
            throw new System.ArgumentOutOfRangeException(nameof(screenPosition));

        float amount = Mathf.Clamp(damage / 100.0f, 0.1f, 1.0f);
        _bloodAmount = Mathf.Max(_bloodAmount, amount);
        Vector2 viewportSize = GetViewport().GetVisibleRect().Size;
        Vector2 impactUv = new(
            viewportSize.X > 0.0f ? screenPosition.X / viewportSize.X : 0.5f,
            viewportSize.Y > 0.0f ? screenPosition.Y / viewportSize.Y : 0.5f);
        _bloodMaterial?.SetShaderParameter("impact_uv", impactUv);
        _bloodMaterial?.SetShaderParameter("blood_amount", _bloodAmount);
        if (_bloodOverlay is not null)
            _bloodOverlay.Visible = true;

        EmitSignal(SignalName.BloodSplatter, screenPosition, amount);
        EmitSignal(SignalName.AudioDistortion, amount);
    }

    private void TryConnectPlayer()
    {
        // Managed flag first: IsInstanceValid(_player) on a freed native
        // instance throws ObjectDisposedException (Godot 4.7 C#), never
        // returns false. IsTeardownStarted is a plain bool field.
        if (_player is not null && !_player.IsTeardownStarted && GodotObject.IsInstanceValid(_player))
            return;
        if (_player is { } stale && stale.IsTeardownStarted)
            _player = null;

        _player = GetTree().GetFirstNodeInGroup("Player") as PlayerController;
        if (_player is not null && !_player.IsTeardownStarted)
            _player.DamageTaken += OnPlayerDamageTaken;
    }

    private void UpdateDangerFromPlayer()
    {
        if (_player is null || _player.IsTeardownStarted || !GodotObject.IsInstanceValid(_player))
        {
            _player = null;
            return;
        }

        float healthRatio = _player.MaxHealth > 0.0f
            ? Mathf.Clamp(_player.Health / _player.MaxHealth, 0.0f, 1.0f)
            : 0.0f;
        SetDangerLevel(1.0f - healthRatio);
    }

    private void OnPlayerDamageTaken(float damage, float remainingHealth)
    {
        Vector2 screenCenter = GetViewport().GetVisibleRect().Size * 0.5f;
        OnPlayerDamaged(damage, screenCenter);
        SetDangerLevel(_player is { MaxHealth: > 0.0f }
            ? 1.0f - Mathf.Clamp(remainingHealth / _player.MaxHealth, 0.0f, 1.0f)
            : 1.0f);
    }

    private static void TriggerHapticFeedback(float intensity)
    {
        float clampedIntensity = Mathf.Clamp(intensity, 0.0f, 1.0f);
        foreach (int device in Input.GetConnectedJoypads())
            Input.StartJoyVibration(device, clampedIntensity * 0.5f, clampedIntensity, 0.15f);
    }
}
