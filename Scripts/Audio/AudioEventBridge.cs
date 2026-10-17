using System;
using Godot;
using ConquerOfDarkness.Core;

namespace ConquerOfDarkness.Audio;

public partial class AudioEventBridge : Node
{
    private EventBus? _eventBus;
    private MusicDirector? _musicDirector;
    private Orchestrator? _orchestrator;

    public override void _Ready()
    {
        _eventBus = EventBus.Instance;
        _musicDirector = GetNodeOrNull<MusicDirector>("../MusicManager/MusicDirector")
            ?? throw new InvalidOperationException(
                "AudioEventBridge requires MusicManager/MusicDirector in its parent scene.");
        _orchestrator = Orchestrator.Instance
            ?? throw new InvalidOperationException("AudioEventBridge requires the Orchestrator autoload.");

        _eventBus.OnStatChanged += OnStatChanged;
        _eventBus.OnGambitExecuted += OnGambitExecuted;
    }

    public override void _ExitTree()
    {
        if (_eventBus is not null && GodotObject.IsInstanceValid(_eventBus))
        {
            _eventBus.OnStatChanged -= OnStatChanged;
            _eventBus.OnGambitExecuted -= OnGambitExecuted;
        }
    }

    private void OnStatChanged(string stat, float value)
    {
        if (!string.Equals(stat, "PlayerHealth", StringComparison.Ordinal))
            return;

        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), "Player health ratio must be finite.");

        float intensity = value < 0.3f
            ? Mathf.Max(0.9f, _orchestrator?.CrisisTension ?? 0.0f)
            : _orchestrator?.CrisisTension ?? 0.0f;
        _musicDirector?.SetIntensity(intensity);

        if (value < 0.3f)
            GD.Print("[AudioEventBridge] Intensidad musical elevada por salud baja.");
    }

    private void OnGambitExecuted(string gambit)
    {
        if (gambit == "JineteSpawn")
        {
            _musicDirector?.NotifyGambitAction(new StringName("jinete_spawn"));
            GD.Print("[AudioEventBridge] Música de Jinete activada.");
        }
        else if (gambit.StartsWith("UnleashedActivated", StringComparison.Ordinal))
        {
            _musicDirector?.NotifyGambitAction(new StringName("unleashed_activated"));
            GD.Print("[AudioEventBridge] Música de Unleashed activada.");
        }
    }
}
