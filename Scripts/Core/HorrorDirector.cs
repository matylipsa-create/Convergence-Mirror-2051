using System;
using Convergence.Binders;
using Godot;

namespace Convergence.Core;

public partial class HorrorDirector : Node
{
    private MusicSfXBinderAgent? _musicBinder;
    private ArtbinderSynapseAgent? _artBinder;
    private VoiceBinderAgent? _voiceBinder;
    private float _targetIntensity;

    [Export(PropertyHint.Range, "0.1,10.0,0.1")]
    public float TransitionSpeed { get; set; } = 1.8f;

    public HorrorLevel CurrentHorror { get; private set; } = HorrorLevel.Calm;
    public float CurrentIntensity { get; private set; }

    public void Configure(
        MusicSfXBinderAgent musicBinder,
        ArtbinderSynapseAgent artBinder,
        VoiceBinderAgent voiceBinder)
    {
        _musicBinder = musicBinder ?? throw new ArgumentNullException(nameof(musicBinder));
        _artBinder = artBinder ?? throw new ArgumentNullException(nameof(artBinder));
        _voiceBinder = voiceBinder ?? throw new ArgumentNullException(nameof(voiceBinder));
    }

    public override void _Ready()
    {
        if (_musicBinder is null || _artBinder is null || _voiceBinder is null)
            throw new InvalidOperationException("HorrorDirector requires all immersion binders.");
        if (!float.IsFinite(TransitionSpeed) || TransitionSpeed <= 0.0f)
            throw new InvalidOperationException("HorrorDirector transition speed must be positive.");

        SetHorrorLevel(HorrorLevel.Calm);
    }

    public override void _Process(double delta)
    {
        float weight = 1.0f - Mathf.Exp(-TransitionSpeed * (float)delta);
        CurrentIntensity = Mathf.Lerp(CurrentIntensity, _targetIntensity, weight);
        if (Mathf.IsEqualApprox(CurrentIntensity, _targetIntensity))
            CurrentIntensity = _targetIntensity;

        GlobalTelemetry? telemetry = AIOrchestrator.Instance?.Telemetry;
        if (telemetry is not null)
            telemetry.HorrorIntensity = CurrentIntensity;
    }

    public void SetHorrorLevel(HorrorLevel level)
    {
        if (!Enum.IsDefined(typeof(HorrorLevel), level))
            throw new ArgumentOutOfRangeException(nameof(level));

        CurrentHorror = level;
        _targetIntensity = GetIntensity(level);
        _musicBinder?.OnHorrorLevelChanged(level, _targetIntensity);
        _artBinder?.OnHorrorLevelChanged(level, _targetIntensity);
        _voiceBinder?.OnHorrorLevelChanged(level, _targetIntensity);
    }

    private static float GetIntensity(HorrorLevel level)
    {
        return level switch
        {
            HorrorLevel.Calm => 0.0f,
            HorrorLevel.Unease => 0.25f,
            HorrorLevel.Dread => 0.6f,
            HorrorLevel.Terror => 0.95f,
            _ => throw new ArgumentOutOfRangeException(nameof(level))
        };
    }
}
