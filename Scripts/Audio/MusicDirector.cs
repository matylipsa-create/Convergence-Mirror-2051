using Godot;

namespace ConquerOfDarkness;

public partial class MusicDirector : Node
{
    private static readonly StringName CombatStartedEvent = new("combat.started");
    private static readonly StringName CombatEndedEvent = new("combat.ended");
    private static readonly StringName BossStartedEvent = new("boss.encounter.started");
    private static readonly StringName BossEndedEvent = new("boss.encounter.ended");
    private static readonly StringName HordeModeEvent = new("game.mode.HordeSurvival");
    private static readonly StringName OpenWorldModeEvent = new("game.mode.OpenWorldPvPvPvE");
    private static readonly StringName CampaignModeEvent = new("game.mode.Campaign");

    [Signal]
    public delegate void MoodChangedEventHandler(StringName moodName);

    [Export(PropertyHint.Range, "0.1,10.0,0.1")]
    public float MoodTransitionSpeed { get; set; } = 1.4f;

    public MusicMood CurrentMood { get; private set; } = MusicMood.Ominous;
    public float Intensity { get; private set; }

    private readonly AdaptiveMusicLayer[] _layers = new AdaptiveMusicLayer[4];
    private Orchestrator? _orchestrator;
    private float _crisis;
    private float _combat;
    private float _boss;
    private float _mode;
    private MusicMood? _moodOverride;
    private MusicMood? _gambitMood;
    private float _gambitMoodRemaining;

    public override void _Ready()
    {
        if (MoodTransitionSpeed <= 0.0f)
        {
            throw new System.InvalidOperationException("MusicDirector MoodTransitionSpeed must be positive.");
        }

        _orchestrator = Orchestrator.Instance
            ?? throw new System.InvalidOperationException("MusicDirector requires the Orchestrator autoload.");
        _crisis = _orchestrator.CrisisTension;
        _orchestrator.CrisisTensionChanged += OnCrisisTensionChanged;
        _orchestrator.GameEventRaised += OnGameEventRaised;
        AddToGroup("MusicDirector");

        var synth = new SynthEngine { Name = "SynthEngine" };
        AddChild(synth);

        AdaptiveMusicRole[] roles =
        {
            AdaptiveMusicRole.Foundation,
            AdaptiveMusicRole.Ostinato,
            AdaptiveMusicRole.Motif,
            AdaptiveMusicRole.Percussion
        };

        for (int i = 0; i < roles.Length; i++)
        {
            var layer = new AdaptiveMusicLayer
            {
                Name = $"{roles[i]}Layer",
                Role = roles[i]
            };
            AddChild(layer);
            layer.SetMood(CurrentMood);
            _layers[i] = layer;
        }
    }

    public override void _Process(double delta)
    {
        if (_gambitMoodRemaining > 0.0f)
        {
            _gambitMoodRemaining = Mathf.Max(0.0f, _gambitMoodRemaining - (float)delta);
            if (_gambitMoodRemaining == 0.0f)
                _gambitMood = null;
        }

        float targetIntensity = Mathf.Clamp(
            _crisis * 0.72f + _combat * 0.32f + _mode + _boss * 0.22f,
            0.0f,
            1.0f);
        float blend = 1.0f - Mathf.Exp(-MoodTransitionSpeed * (float)delta);
        Intensity = Mathf.Lerp(Intensity, targetIntensity, blend);

        MusicMood nextMood = _moodOverride ?? _gambitMood ?? SelectMood(Intensity, _boss);
        if (nextMood != CurrentMood)
        {
            ApplyMood(nextMood);
        }

        foreach (AdaptiveMusicLayer layer in _layers)
        {
            if (GodotObject.IsInstanceValid(layer))
            {
                layer.SetIntensity(Intensity);
            }
        }
    }

    public override void _ExitTree()
    {
        if (_orchestrator is not null && GodotObject.IsInstanceValid(_orchestrator))
        {
            _orchestrator.CrisisTensionChanged -= OnCrisisTensionChanged;
            _orchestrator.GameEventRaised -= OnGameEventRaised;
        }
    }

    public void SetMood(MusicMood mood)
    {
        if (!System.Enum.IsDefined(mood))
        {
            throw new System.ArgumentOutOfRangeException(nameof(mood), mood, "Unknown music mood.");
        }

        _moodOverride = mood;
        ApplyMood(mood);
    }

    public void ClearMoodOverride()
    {
        _moodOverride = null;
    }

    public void NotifyGambitAction(StringName actionId)
    {
        MusicMood? mood = actionId.ToString() switch
        {
            "cover" => MusicMood.Pursuit,
            "heal" => MusicMood.Ominous,
            "grenade" => MusicMood.Combat,
            "star_gate" => MusicMood.LastEmber,
            "mutagen_regeneration" => MusicMood.Ominous,
            "mutagen_strength" => MusicMood.Combat,
            "mutagen_speed" => MusicMood.Pursuit,
            "mutagen_perception" => MusicMood.Inferno,
            "mutagen_anomaly" => MusicMood.LastEmber,
            "jinete_spawn" => MusicMood.Inferno,
            "unleashed_activated" => MusicMood.Combat,
            _ => null
        };

        if (mood is null)
            return;

        _gambitMood = mood;
        _gambitMoodRemaining = 4.0f;
        if (_moodOverride is null)
            ApplyMood(mood.Value);
    }

    private void ApplyMood(MusicMood mood)
    {
        if (mood == CurrentMood)
        {
            return;
        }

        CurrentMood = mood;
        foreach (AdaptiveMusicLayer layer in _layers)
        {
            if (GodotObject.IsInstanceValid(layer))
            {
                layer.SetMood(mood);
            }
        }

        EmitSignal(SignalName.MoodChanged, new StringName(mood.ToString()));
    }

    public void SetIntensity(float intensity)
    {
        _crisis = Mathf.Clamp(intensity, 0.0f, 1.0f);
    }

    private static MusicMood SelectMood(float intensity, float bossIntensity)
    {
        if (bossIntensity >= 0.5f)
        {
            return MusicMood.LastEmber;
        }

        return intensity switch
        {
            >= 0.82f => MusicMood.Inferno,
            >= 0.58f => MusicMood.Combat,
            >= 0.32f => MusicMood.Pursuit,
            _ => MusicMood.Ominous
        };
    }

    private void OnCrisisTensionChanged(float value)
    {
        _crisis = Mathf.Clamp(value, 0.0f, 1.0f);
    }

    private void OnGameEventRaised(StringName eventName, Variant payload)
    {
        if (eventName == CombatStartedEvent)
        {
            _combat = 0.72f;
        }
        else if (eventName == CombatEndedEvent)
        {
            _combat = 0.0f;
            _boss = 0.0f;
        }
        else if (eventName == BossStartedEvent)
        {
            _combat = 1.0f;
            _boss = 1.0f;
        }
        else if (eventName == BossEndedEvent)
        {
            _boss = 0.0f;
            _combat = 0.0f;
        }
        else if (eventName == HordeModeEvent)
        {
            _mode = 0.08f;
        }
        else if (eventName == OpenWorldModeEvent)
        {
            _mode = 0.12f;
        }
        else if (eventName == CampaignModeEvent)
        {
            _mode = 0.0f;
        }
    }
}
