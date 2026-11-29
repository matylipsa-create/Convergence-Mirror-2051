using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public partial class AdaptiveMusicTestRunner : Node
{
    private int _failures;
    private int _cases;

    public override void _Ready()
    {
        MusicMood[] moods =
        {
            MusicMood.Ominous,
            MusicMood.Pursuit,
            MusicMood.Combat,
            MusicMood.Inferno,
            MusicMood.LastEmber
        };

        AdaptiveMusicRole[] roles =
        {
            AdaptiveMusicRole.Foundation,
            AdaptiveMusicRole.Ostinato,
            AdaptiveMusicRole.Motif,
            AdaptiveMusicRole.Percussion
        };

        foreach (MusicMood mood in moods)
        {
            int tempo = MidiGenerator.GetTempo(mood);
            Assert(tempo is >= 60 and <= 180, $"{mood} has an invalid tempo: {tempo}.");

            foreach (AdaptiveMusicRole role in roles)
            {
                bool generatedNote = false;
                for (int step = 0; step < 64; step++)
                {
                    if (!MidiGenerator.TryGenerate(mood, role, step, 0.9f, out MidiNoteEvent note))
                    {
                        continue;
                    }

                    generatedNote = true;
                    Assert(note.Note is >= 0 and <= 127, $"{mood}/{role} generated an invalid MIDI note.");
                    Assert(note.Velocity is > 0.0f and <= 1.0f, $"{mood}/{role} generated invalid velocity.");
                    Assert(note.Duration > 0.0f, $"{mood}/{role} generated a non-positive note duration.");
                }

                Assert(generatedNote, $"{mood}/{role} generated no notes across four bars.");
            }
        }

        MusicDirector director = GetNode<MusicDirector>(
            "/root/Orchestrator/MusicManager/MusicDirector");
        Assert(director.HasNode("SynthEngine"), "MusicDirector did not create its synth engine.");
        foreach (AdaptiveMusicRole role in roles)
        {
            Assert(director.HasNode($"{role}Layer"), $"MusicDirector is missing the {role} layer.");
        }

        TestMusicCueTranslation();

        foreach (MusicMood mood in moods)
        {
            director.SetMood(mood);
            Assert(director.CurrentMood == mood, $"MusicDirector did not accept mood {mood}.");
        }

        director.ClearMoodOverride();
        director.NotifyGambitAction("cover");
        Assert(director.CurrentMood == MusicMood.Pursuit, "Cover did not select the Pursuit mood.");
        director.NotifyGambitAction("heal");
        Assert(director.CurrentMood == MusicMood.Ominous, "Heal did not select the Ominous mood.");
        director.NotifyGambitAction("grenade");
        Assert(director.CurrentMood == MusicMood.Combat, "Grenade did not select the Combat mood.");
        director.NotifyGambitAction("star_gate");
        Assert(director.CurrentMood == MusicMood.LastEmber, "StarGate did not select the LastEmber mood.");

        GD.Print($"Adaptive music tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases={_cases}.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestMusicCueTranslation()
    {
        Orchestrator orchestrator = Orchestrator.Instance
            ?? throw new System.InvalidOperationException("Orchestrator was not initialized.");
        MusicDirector director = GetNode<MusicDirector>(
            "/root/Orchestrator/MusicManager/MusicDirector");
        MusicCueTranslator translator = GetNode<MusicCueTranslator>(
            "/root/Orchestrator/MusicCueTranslator");
        var cues = new List<MusicCue>();
        translator.CueRaised += OnCueRaised;
        float originalTension = orchestrator.CrisisTension;
        try
        {
            (string EventName, MusicCueKind Kind)[] eventCases =
            {
                ("combat.started", MusicCueKind.CombatStarted),
                ("combat.ended", MusicCueKind.CombatEnded),
                ("boss.encounter.started", MusicCueKind.BossEncounterStarted),
                ("boss.encounter.ended", MusicCueKind.BossEncounterEnded),
                ("game.mode.Campaign", MusicCueKind.CampaignModeSelected),
                ("game.mode.HordeSurvival", MusicCueKind.HordeModeSelected),
                ("game.mode.OpenWorldPvPvPvE", MusicCueKind.OpenWorldModeSelected)
            };

            foreach ((string eventName, MusicCueKind expectedKind) in eventCases)
            {
                int previousCount = cues.Count;
                orchestrator.RaiseGameEvent(new StringName(eventName), default);
                Assert(cues.Count == previousCount + 1,
                    $"{eventName} did not produce exactly one music cue.");
                if (cues.Count > previousCount)
                {
                    Assert(cues[^1].Kind == expectedKind, $"{eventName} produced the wrong cue.");
                    if (expectedKind == MusicCueKind.CombatStarted)
                    {
                        float previousIntensity = director.Intensity;
                        director._Process(0.1);
                        Assert(director.Intensity > previousIntensity,
                            "MusicDirector did not consume the typed combat cue.");
                    }
                }
            }

            float tension = Mathf.IsEqualApprox(originalTension, 0.35f) ? 0.65f : 0.35f;
            int cuesBeforeTension = cues.Count;
            orchestrator.SetCrisisTension(tension);
            Assert(cues.Count == cuesBeforeTension + 1, "Tension change did not produce one music cue.");
            if (cues.Count > cuesBeforeTension)
            {
                Assert(cues[^1].Kind == MusicCueKind.TensionChanged,
                    "Tension change produced the wrong cue.");
                Assert(Mathf.IsEqualApprox(cues[^1].Value, tension),
                    "Tension cue did not preserve its value.");
            }

            int cuesBeforeUnknownEvent = cues.Count;
            orchestrator.RaiseGameEvent(new StringName("test.unmapped_event"), default);
            Assert(cues.Count == cuesBeforeUnknownEvent, "An unmapped game event produced a music cue.");
        }
        finally
        {
            orchestrator.SetCrisisTension(originalTension);
            translator.CueRaised -= OnCueRaised;
        }

        void OnCueRaised(MusicCue cue) => cues.Add(cue);
    }

    private void Assert(bool condition, string message)
    {
        _cases++;
        if (condition)
        {
            return;
        }

        _failures++;
        GD.PushError(message);
    }
}
