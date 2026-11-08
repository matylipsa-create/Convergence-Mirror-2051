using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class MusicManager : Node
{
    private static readonly StringName CampaignModeEvent = new("game.mode.Campaign");
    private static readonly StringName HordeModeEvent = new("game.mode.HordeSurvival");
    private static readonly StringName OpenWorldModeEvent = new("game.mode.OpenWorldPvPvPvE");
    private static readonly StringName CombatStartedEvent = new("combat.started");
    private static readonly StringName CombatEndedEvent = new("combat.ended");
    private static readonly StringName BossStartedEvent = new("boss.encounter.started");
    private static readonly StringName BossEndedEvent = new("boss.encounter.ended");

    [Export]
    public AudioStream? AmbientTrack { get; set; }

    [Export]
    public AudioStream? IntensityTrack { get; set; }

    [Export]
    public AudioStream? PercussionTrack { get; set; }

    [Export]
    public AudioStream? DistortionTrack { get; set; }

    [Export(PropertyHint.Range, "0.1,20.0,0.1")]
    public float FadeSpeed { get; set; } = 2.5f;

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float PercussionStartTension { get; set; } = 0.25f;

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float DistortionStartTension { get; set; } = 0.7f;

    private AudioStreamPlayer? _ambientPlayer;
    private AudioStreamPlayer? _intensityPlayer;
    private AudioStreamPlayer? _percussionPlayer;
    private AudioStreamPlayer? _distortionPlayer;
    private Orchestrator? _orchestrator;
    private float _tension;
    private float _combatIntensity;
    private float _bossIntensity;
    private float _modeIntensity;
    private float _horrorIntensity;
    private float _ambientVolumeDb = -60.0f;
    private float _intensityVolumeDb = -60.0f;
    private float _percussionVolumeDb = -60.0f;
    private float _distortionVolumeDb = -60.0f;

    public override void _Ready()
    {
        if (FadeSpeed <= 0.0f ||
            PercussionStartTension < 0.0f ||
            DistortionStartTension < 0.0f)
        {
            throw new InvalidOperationException("MusicManager export values are outside their valid range.");
        }

        _ambientPlayer = GetNode<AudioStreamPlayer>("AmbientLayer");
        _intensityPlayer = GetNode<AudioStreamPlayer>("IntensityLayer");
        _percussionPlayer = GetNode<AudioStreamPlayer>("PercussionLayer");
        _distortionPlayer = GetNode<AudioStreamPlayer>("DistortionLayer");
        AddToGroup("MusicManagers");

        ConfigurePlayer(_ambientPlayer, AmbientTrack);
        ConfigurePlayer(_intensityPlayer, IntensityTrack);
        ConfigurePlayer(_percussionPlayer, PercussionTrack);
        ConfigurePlayer(_distortionPlayer, DistortionTrack);

        _orchestrator = Orchestrator.Instance;
        if (_orchestrator is null)
        {
            throw new InvalidOperationException(
                "MusicManager requires the Orchestrator Autoload to be initialized.");
        }

        _orchestrator.CrisisTensionChanged += OnCrisisTensionChanged;
        _orchestrator.GameEventRaised += OnGameEventRaised;
        _tension = _orchestrator.CrisisTension;
    }

    public override void _Process(double delta)
    {
        float effectiveIntensity = Mathf.Clamp(
            _tension * 0.75f + _combatIntensity * 0.4f + _modeIntensity +
            _bossIntensity * 0.2f + _horrorIntensity * 0.35f,
            0.0f,
            1.0f);
        float transition = 1.0f - Mathf.Exp(-FadeSpeed * (float)delta);

        _ambientVolumeDb = FadeVolume(
            _ambientPlayer,
            _ambientVolumeDb,
            Mathf.Lerp(-2.0f, -18.0f, effectiveIntensity),
            transition);
        _intensityVolumeDb = FadeVolume(
            _intensityPlayer,
            _intensityVolumeDb,
            Mathf.Lerp(-60.0f, -4.0f, effectiveIntensity),
            transition);

        float percussionAmount = SmoothThreshold(PercussionStartTension, effectiveIntensity);
        _percussionVolumeDb = FadeVolume(
            _percussionPlayer,
            _percussionVolumeDb,
            Mathf.Lerp(-60.0f, -3.0f, percussionAmount),
            transition);

        float distortionThreshold = Mathf.Clamp(
            DistortionStartTension - _bossIntensity * 0.25f,
            0.0f,
            1.0f);
        float distortionAmount = SmoothThreshold(distortionThreshold, effectiveIntensity);
        _distortionVolumeDb = FadeVolume(
            _distortionPlayer,
            _distortionVolumeDb,
            Mathf.Lerp(-60.0f, -7.0f, distortionAmount),
            transition);
    }

    public override void _ExitTree()
    {
        if (_orchestrator is not null && GodotObject.IsInstanceValid(_orchestrator))
        {
            _orchestrator.CrisisTensionChanged -= OnCrisisTensionChanged;
            _orchestrator.GameEventRaised -= OnGameEventRaised;
        }
    }

    public void SetCombatIntensity(float value)
    {
        _combatIntensity = Mathf.Clamp(value, 0.0f, 1.0f);
    }

    public void SetBossIntensity(float value)
    {
        _bossIntensity = Mathf.Clamp(value, 0.0f, 1.0f);
    }

    public void SetHorrorIntensity(float value)
    {
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value));
        _horrorIntensity = Mathf.Clamp(value, 0.0f, 1.0f);
    }

    public void SetReactiveTension(float value)
    {
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value));

        float pitchScale = Mathf.Lerp(0.98f, 1.04f, Mathf.Clamp(value, 0.0f, 1.0f));
        SetPitchScale(_ambientPlayer, pitchScale);
        SetPitchScale(_intensityPlayer, pitchScale);
        SetPitchScale(_percussionPlayer, pitchScale);
        SetPitchScale(_distortionPlayer, pitchScale);
    }

    private static void ConfigurePlayer(AudioStreamPlayer player, AudioStream? stream)
    {
        player.Stream = stream;
        player.VolumeDb = -60.0f;
        if (stream is not null)
        {
            player.Play();
        }
    }

    private static float FadeVolume(
        AudioStreamPlayer? player,
        float currentVolumeDb,
        float targetVolumeDb,
        float transition)
    {
        if (player is null || player.Stream is null)
        {
            return -60.0f;
        }

        float volumeDb = Mathf.Lerp(currentVolumeDb, targetVolumeDb, transition);
        player.VolumeDb = volumeDb;
        return volumeDb;
    }

    private static void SetPitchScale(AudioStreamPlayer? player, float pitchScale)
    {
        if (player?.Stream is not null)
            player.PitchScale = pitchScale;
    }

    private static float SmoothThreshold(float threshold, float value)
    {
        float range = 1.0f - threshold;
        if (range <= Mathf.Epsilon)
        {
            return value >= 1.0f ? 1.0f : 0.0f;
        }

        float normalized = Mathf.Clamp((value - threshold) / range, 0.0f, 1.0f);
        return normalized * normalized * (3.0f - 2.0f * normalized);
    }

    private void OnCrisisTensionChanged(float value)
    {
        _tension = Mathf.Clamp(value, 0.0f, 1.0f);
    }

    private void OnGameEventRaised(StringName eventName, Variant payload)
    {
        if (eventName == CampaignModeEvent)
        {
            _modeIntensity = 0.0f;
        }
        else if (eventName == HordeModeEvent)
        {
            _modeIntensity = 0.08f;
        }
        else if (eventName == OpenWorldModeEvent)
        {
            _modeIntensity = 0.12f;
        }
        else if (eventName == CombatStartedEvent)
        {
            SetCombatIntensity(0.65f);
        }
        else if (eventName == CombatEndedEvent)
        {
            SetCombatIntensity(0.0f);
            SetBossIntensity(0.0f);
        }
        else if (eventName == BossStartedEvent)
        {
            SetCombatIntensity(1.0f);
            SetBossIntensity(1.0f);
        }
        else if (eventName == BossEndedEvent)
        {
            SetBossIntensity(0.0f);
            SetCombatIntensity(0.0f);
        }
    }
}
