using System;
using Godot;

namespace ConquerOfDarkness;

public enum MusicCueKind
{
    TensionChanged,
    CampaignModeSelected,
    HordeModeSelected,
    OpenWorldModeSelected,
    CombatStarted,
    CombatEnded,
    BossEncounterStarted,
    BossEncounterEnded
}

public readonly record struct MusicCue(MusicCueKind Kind, float Value = 0.0f);

[GlobalClass]
public partial class MusicCueTranslator : Node
{
    private static readonly StringName CampaignModeEvent = new("game.mode.Campaign");
    private static readonly StringName HordeModeEvent = new("game.mode.HordeSurvival");
    private static readonly StringName OpenWorldModeEvent = new("game.mode.OpenWorldPvPvPvE");
    private static readonly StringName CombatStartedEvent = new("combat.started");
    private static readonly StringName CombatEndedEvent = new("combat.ended");
    private static readonly StringName BossStartedEvent = new("boss.encounter.started");
    private static readonly StringName BossEndedEvent = new("boss.encounter.ended");

    private Orchestrator? _orchestrator;

    public event Action<MusicCue>? CueRaised;

    public float CurrentTension { get; private set; }

    public override void _Ready()
    {
        _orchestrator = Orchestrator.Instance
            ?? throw new InvalidOperationException("MusicCueTranslator requires the Orchestrator autoload.");
        CurrentTension = Mathf.Clamp(_orchestrator.CrisisTension, 0.0f, 1.0f);
        _orchestrator.CrisisTensionChanged += OnCrisisTensionChanged;
        _orchestrator.GameEventRaised += OnGameEventRaised;
    }

    public override void _ExitTree()
    {
        if (_orchestrator is not null && GodotObject.IsInstanceValid(_orchestrator))
        {
            _orchestrator.CrisisTensionChanged -= OnCrisisTensionChanged;
            _orchestrator.GameEventRaised -= OnGameEventRaised;
        }
    }

    private void OnCrisisTensionChanged(float value)
    {
        CurrentTension = Mathf.Clamp(value, 0.0f, 1.0f);
        CueRaised?.Invoke(new MusicCue(MusicCueKind.TensionChanged, CurrentTension));
    }

    private void OnGameEventRaised(StringName eventName, Variant payload)
    {
        _ = payload;
        if (eventName == CampaignModeEvent)
            RaiseCue(MusicCueKind.CampaignModeSelected);
        else if (eventName == HordeModeEvent)
            RaiseCue(MusicCueKind.HordeModeSelected);
        else if (eventName == OpenWorldModeEvent)
            RaiseCue(MusicCueKind.OpenWorldModeSelected);
        else if (eventName == CombatStartedEvent)
            RaiseCue(MusicCueKind.CombatStarted);
        else if (eventName == CombatEndedEvent)
            RaiseCue(MusicCueKind.CombatEnded);
        else if (eventName == BossStartedEvent)
            RaiseCue(MusicCueKind.BossEncounterStarted);
        else if (eventName == BossEndedEvent)
            RaiseCue(MusicCueKind.BossEncounterEnded);
    }

    private void RaiseCue(MusicCueKind kind) =>
        CueRaised?.Invoke(new MusicCue(kind));
}
