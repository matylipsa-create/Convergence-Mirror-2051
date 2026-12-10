using System.Collections.Generic;
using Godot;
using Convergence.Binders;
using Convergence.Core;

namespace ConquerOfDarkness;

public partial class AdaptiveMusicTestRunner : Node
{
    private int _failures;
    private int _cases;

    public override void _Ready()
    {
        TestMusicSfxRules();
        TestMusicSfxBinderIntegration();
        TestVoiceSfxRules();
        TestVoiceBinderIntegration();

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

    private void TestMusicSfxRules()
    {
        MusicSfxDecision calm = MusicSfxRules.Evaluate(
            0.1f,
            HorrorLevel.Calm,
            0.1f,
            0.1f,
            true,
            default);
        Assert(!calm.IsTensionElevated &&
               !calm.IsHorrorPressureHigh &&
               !calm.IsClaustrophobiaHigh &&
               calm.IsMusicManagerAvailable &&
               !calm.IsBiasThresholdMet &&
               calm.SelectedBranch == MusicSfxBranch.C,
            "The five calm-state booleans did not resolve to the C baseline.");

        MusicSfxBiasSnapshot equalBias = new(3, 2, 3, 2, 3, 2);
        MusicSfxDecision cTie = MusicSfxRules.Evaluate(
            0.1f, HorrorLevel.Calm, 0.1f, 0.1f, true, in equalBias);
        Assert(cTie.IsBiasThresholdMet &&
               Mathf.IsEqualApprox((float)cTie.BiasShare, 0.60f) &&
               cTie.BiasWinner == MusicSfxBranch.C &&
               cTie.SelectedBranch == MusicSfxBranch.C,
            "Exactly 60% bias or the C-first three-way tie-break failed.");

        MusicSfxBiasSnapshot dTieBias = new(2, 3, 3, 2, 3, 2);
        MusicSfxDecision dTie = MusicSfxRules.Evaluate(
            0.1f, HorrorLevel.Calm, 0.1f, 0.1f, true, in dTieBias);
        Assert(dTie.IsBiasThresholdMet &&
               dTie.BiasWinner == MusicSfxBranch.D &&
               dTie.SelectedBranch == MusicSfxBranch.D,
            "The D-before-F tie-break failed when C was below threshold.");

        MusicSfxBiasSnapshot fBias = new(2, 3, 2, 3, 3, 2);
        MusicSfxDecision fWinner = MusicSfxRules.Evaluate(
            0.1f, HorrorLevel.Calm, 0.1f, 0.1f, true, in fBias);
        Assert(fWinner.BiasWinner == MusicSfxBranch.F &&
               fWinner.SelectedBranch == MusicSfxBranch.F,
            "The F branch was not selected when it alone met the bias threshold.");

        MusicSfxBiasSnapshot belowThreshold = new(5, 4, 5, 4, 5, 4);
        MusicSfxDecision noQualifiedBias = MusicSfxRules.Evaluate(
            0.1f, HorrorLevel.Calm, 0.1f, 0.1f, true, in belowThreshold);
        Assert(!noQualifiedBias.IsBiasThresholdMet &&
               noQualifiedBias.SelectedBranch == MusicSfxBranch.C,
            "Bias below 60% did not preserve the calm baseline.");

        MusicSfxDecision tension = MusicSfxRules.Evaluate(
            0.60f,
            HorrorLevel.Calm,
            0.1f,
            0.1f,
            true,
            in fBias);
        Assert(tension.IsTensionElevated &&
               tension.SelectedBranch == MusicSfxBranch.D &&
               tension.TargetHorrorIntensity >= 0.30f,
            "The tension rule did not select D or route its crescendo intensity.");

        MusicSfxBiasSnapshot emptyBias = default;
        MusicSfxDecision horror = MusicSfxRules.Evaluate(
            0.9f,
            HorrorLevel.Dread,
            0.6f,
            0.1f,
            true,
            in emptyBias);
        Assert(horror.IsHorrorPressureHigh &&
               horror.SelectedBranch == MusicSfxBranch.F,
            "Horror pressure did not take priority over tension and select F.");

        MusicSfxDecision claustrophobia = MusicSfxRules.Evaluate(
            0.1f,
            HorrorLevel.Calm,
            0.1f,
            0.51f,
            true,
            in emptyBias);
        Assert(claustrophobia.IsClaustrophobiaHigh &&
               claustrophobia.SelectedBranch == MusicSfxBranch.F &&
               claustrophobia.TargetHorrorIntensity >= 0.55f,
            "Claustrophobia pressure did not select F and raise the horror mix.");

        MusicSfxDecision noManager = MusicSfxRules.Evaluate(
            0.9f,
            HorrorLevel.Terror,
            0.95f,
            0.9f,
            false,
            in equalBias);
        Assert(!noManager.IsMusicManagerAvailable &&
               noManager.SelectedBranch == MusicSfxBranch.C &&
               noManager.AppliedRule == MusicSfxRule.MusicManagerUnavailable,
            "The no-manager fallback did not remain safe and deterministic.");
    }

    private void TestVoiceSfxRules()
    {
        VoiceSfxBiasSnapshot noBias = default;
        VoiceSfxDecision neutral = VoiceSfxRules.Evaluate(
            HorrorLevel.Calm,
            0.1f,
            string.Empty,
            true,
            in noBias);
        Assert(!neutral.HasVoiceIntent &&
               !neutral.IsConcernedIntent &&
               !neutral.IsHorrorElevated &&
               neutral.IsCaptureAvailable &&
               !neutral.IsBiasThresholdMet &&
               neutral.SelectedBranch == VoiceSfxBranch.C &&
               neutral.AppliedRule == VoiceSfxRule.NeutralBaseline,
            "The five neutral-state voice booleans did not resolve to the C baseline.");

        VoiceSfxBiasSnapshot equalBias = new(3, 2, 3, 2, 3, 2);
        VoiceSfxDecision cTie = VoiceSfxRules.Evaluate(
            HorrorLevel.Calm, 0.1f, string.Empty, true, in equalBias);
        Assert(cTie.IsBiasThresholdMet &&
               Mathf.IsEqualApprox((float)cTie.BiasShare, 0.60f) &&
               cTie.BiasWinner == VoiceSfxBranch.C &&
               cTie.SelectedBranch == VoiceSfxBranch.C,
            "Exactly 60% bias or the C-first three-way tie-break failed.");

        VoiceSfxBiasSnapshot dTieBias = new(2, 3, 3, 2, 3, 2);
        VoiceSfxDecision dTie = VoiceSfxRules.Evaluate(
            HorrorLevel.Calm, 0.1f, string.Empty, true, in dTieBias);
        Assert(dTie.IsBiasThresholdMet &&
               dTie.BiasWinner == VoiceSfxBranch.D &&
               dTie.SelectedBranch == VoiceSfxBranch.D,
            "The D-before-F tie-break failed when C was below threshold.");

        VoiceSfxBiasSnapshot fBias = new(2, 3, 2, 3, 3, 2);
        VoiceSfxDecision fWinner = VoiceSfxRules.Evaluate(
            HorrorLevel.Calm, 0.1f, string.Empty, true, in fBias);
        Assert(fWinner.BiasWinner == VoiceSfxBranch.F &&
               fWinner.SelectedBranch == VoiceSfxBranch.F,
            "The F branch was not selected when it alone met the bias threshold.");

        VoiceSfxBiasSnapshot belowThreshold = new(5, 4, 5, 4, 5, 4);
        VoiceSfxDecision noQualifiedBias = VoiceSfxRules.Evaluate(
            HorrorLevel.Calm, 0.1f, string.Empty, true, in belowThreshold);
        Assert(!noQualifiedBias.IsBiasThresholdMet &&
               noQualifiedBias.SelectedBranch == VoiceSfxBranch.C,
            "Voice bias below 60% did not preserve the calm baseline.");

        VoiceSfxDecision concerned = VoiceSfxRules.Evaluate(
            HorrorLevel.Calm, 0.1f, "Necesito AYUDA", false, in noBias);
        Assert(concerned.HasVoiceIntent &&
               concerned.IsConcernedIntent &&
               !concerned.IsHorrorElevated &&
               !concerned.IsCaptureAvailable &&
               concerned.SelectedBranch == VoiceSfxBranch.D,
            "A received concern intent was discarded when capture was unavailable.");

        VoiceSfxDecision horror = VoiceSfxRules.Evaluate(
            HorrorLevel.Dread, 0.6f, "fear", true, in noBias);
        Assert(horror.HasVoiceIntent &&
               horror.IsConcernedIntent &&
               horror.IsHorrorElevated &&
               horror.IsCaptureAvailable &&
               !horror.IsBiasThresholdMet &&
               horror.SelectedBranch == VoiceSfxBranch.F &&
               horror.AppliedRule == VoiceSfxRule.HorrorEscalation,
            "Horror and a concerned voice intent did not take the F branch.");

        VoiceSfxDecision noCapture = VoiceSfxRules.Evaluate(
            HorrorLevel.Terror, 0.95f, string.Empty, false, in equalBias);
        Assert(noCapture.IsHorrorElevated &&
               !noCapture.IsCaptureAvailable &&
               noCapture.SelectedBranch == VoiceSfxBranch.C &&
               noCapture.AppliedRule == VoiceSfxRule.CaptureUnavailableFallback,
            "Missing capture did not select the safe C fallback without voice intent.");
    }

    private void TestVoiceBinderIntegration()
    {
        AIOrchestrator orchestrator = AIOrchestrator.Instance
            ?? throw new System.InvalidOperationException("AIOrchestrator was not initialized.");
        VoiceBinderAgent binder = orchestrator.GetNode<VoiceBinderAgent>("VoiceBinderAgent");
        HorrorDirector horrorDirector = orchestrator.GetNode<HorrorDirector>("HorrorDirector");
        GlobalTelemetry telemetry = orchestrator.Telemetry;
        float originalHorrorIntensity = telemetry.HorrorIntensity;
        string originalIntent = telemetry.LatestVoiceIntent;
        HorrorLevel originalHorror = horrorDirector.CurrentHorror;

        try
        {
            horrorDirector.SetHorrorLevel(HorrorLevel.Calm);
            telemetry.HorrorIntensity = 0.0f;
            telemetry.LatestVoiceIntent = string.Empty;
            binder.SynapseProcess(0.0, telemetry);
            Assert(binder.IsCaptureAvailable,
                "VoiceBinderAgent did not bind the configured Microphone AudioEffectCapture.");

            telemetry.LatestVoiceIntent = "Necesito ayuda";
            binder.SynapseProcess(1.0 / 60.0, telemetry);
            Assert(binder.CurrentDecision.HasVoiceIntent &&
                   binder.CurrentDecision.IsConcernedIntent &&
                   !binder.CurrentDecision.IsHorrorElevated &&
                   binder.CurrentDecision.IsCaptureAvailable &&
                   binder.CurrentDecision.SelectedBranch == VoiceSfxBranch.D,
                "AIOrchestrator intent telemetry did not reach the D concern branch.");
            VoiceSfxBiasSnapshot firstIntentBias = binder.BiasSnapshot;
            binder.SynapseProcess(1.0 / 60.0, telemetry);
            Assert(binder.BiasSnapshot == firstIntentBias,
                "A persistent LatestVoiceIntent was counted repeatedly instead of once per change.");

            horrorDirector.SetHorrorLevel(HorrorLevel.Dread);
            Assert(binder.CurrentHorror == HorrorLevel.Dread &&
                   binder.CurrentDecision.IsHorrorElevated &&
                   binder.CurrentDecision.SelectedBranch == VoiceSfxBranch.F,
                "HorrorDirector did not route the voice decision to F.");

            telemetry.LatestVoiceIntent = "posición actual";
            binder.SynapseProcess(1.0 / 60.0, telemetry);
            Assert(binder.CurrentDecision.HasVoiceIntent &&
                   !binder.CurrentDecision.IsConcernedIntent &&
                   binder.CurrentDecision.IsHorrorElevated &&
                   binder.CurrentDecision.SelectedBranch == VoiceSfxBranch.F,
                "A non-concerned voice intent was not classified in elevated horror.");

            horrorDirector.SetHorrorLevel(HorrorLevel.Calm);
            telemetry.HorrorIntensity = 0.0f;
            telemetry.LatestVoiceIntent = string.Empty;
            binder.SynapseProcess(1.0 / 60.0, telemetry);
            Assert(!binder.CurrentDecision.HasVoiceIntent &&
                   !binder.CurrentDecision.IsHorrorElevated &&
                   binder.CurrentDecision.SelectedBranch == VoiceSfxBranch.C,
                "Returning to calm with no intent did not restore the C baseline.");
        }
        finally
        {
            telemetry.HorrorIntensity = originalHorrorIntensity;
            telemetry.LatestVoiceIntent = originalIntent;
            horrorDirector.SetHorrorLevel(originalHorror);
            binder.SynapseProcess(0.01, telemetry);
        }
    }

    private void TestMusicSfxBinderIntegration()
    {
        AIOrchestrator orchestrator = AIOrchestrator.Instance
            ?? throw new System.InvalidOperationException("AIOrchestrator was not initialized.");
        MusicSfXBinderAgent binder = orchestrator.GetNode<MusicSfXBinderAgent>(
            "MusicSfXBinderAgent");
        MusicManager manager = GetNode<MusicManager>("/root/Orchestrator/MusicManager");
        HorrorDirector horrorDirector = orchestrator.GetNode<HorrorDirector>("HorrorDirector");
        GlobalTelemetry telemetry = orchestrator.Telemetry;
        float originalTension = telemetry.CurrentTensionLevel;
        float originalHorrorIntensity = telemetry.HorrorIntensity;
        float originalClaustrophobia = telemetry.ClaustrophobiaLevel;
        HorrorLevel originalHorror = horrorDirector.CurrentHorror;

        try
        {
            binder.SynapseProcess(1.1, telemetry);
            Assert(ReferenceEquals(binder.BoundMusicManager, manager),
                "The music binder did not resolve the registered MusicManager.");
            int lookupAttempts = binder.MusicManagerResolutionAttempts;
            for (int frame = 0; frame < 60; frame++)
                binder.SynapseProcess(1.0 / 60.0, telemetry);
            Assert(binder.MusicManagerResolutionAttempts == lookupAttempts,
                "The binder repeated MusicManager scene lookups after a successful bind.");

            horrorDirector.SetHorrorLevel(HorrorLevel.Calm);
            telemetry.CurrentTensionLevel = 0.7f;
            telemetry.HorrorIntensity = 0.0f;
            telemetry.ClaustrophobiaLevel = 0.1f;
            binder.SynapseProcess(0.01, telemetry);
            Assert(binder.CurrentDecision.IsTensionElevated &&
                   binder.CurrentDecision.SelectedBranch == MusicSfxBranch.D &&
                   binder.AppliedHorrorIntensity >= 0.35f,
                "AIOrchestrator tension telemetry did not reach the dynamic music branch.");

            telemetry.CurrentTensionLevel = 0.1f;
            horrorDirector.SetHorrorLevel(HorrorLevel.Terror);
            Assert(binder.CurrentHorror == HorrorLevel.Terror &&
                   binder.CurrentDecision.IsHorrorPressureHigh &&
                   binder.CurrentDecision.SelectedBranch == MusicSfxBranch.F &&
                   Mathf.IsEqualApprox(binder.AppliedHorrorIntensity, 0.95f),
                "HorrorDirector intensity did not reach the F horror mix.");

            horrorDirector.SetHorrorLevel(HorrorLevel.Calm);
            telemetry.HorrorIntensity = 0.1f;
            telemetry.ClaustrophobiaLevel = 0.75f;
            binder.SynapseProcess(0.01, telemetry);
            Assert(binder.CurrentDecision.IsClaustrophobiaHigh &&
                   binder.CurrentDecision.SelectedBranch == MusicSfxBranch.F &&
                   binder.AppliedHorrorIntensity > 0.8f,
                "AIOrchestrator claustrophobia telemetry did not raise the F mix.");
        }
        finally
        {
            telemetry.CurrentTensionLevel = originalTension;
            telemetry.HorrorIntensity = originalHorrorIntensity;
            telemetry.ClaustrophobiaLevel = originalClaustrophobia;
            horrorDirector.SetHorrorLevel(originalHorror);
            binder.SynapseProcess(0.01, telemetry);
        }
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
