using Godot;
using Convergence.Binders;
using Convergence.Progression;

namespace ConquerOfDarkness;

public partial class EnemyFactoryTestRunner : Node
{
    private const int ExpectedEnemyProfileCount = 27;
    private int _failures;

    public override void _Ready() => Callable.From(RunTests).CallDeferred();

    private async void RunTests()
    {
        TestStudyRules();
        TestPathRules();
        Assert(EnemyStudyCatalog.ProfileCount == 5,
            "The enemy study catalog did not load all five movement profiles.");
        foreach (string profileId in new[] { "STALKER", "BRUTE", "SWARM", "ABERRANT", "COLOSSAL" })
        {
            EnemyStudyProfile profile = EnemyStudyCatalog.Get(profileId);
            Assert(EnemyStudyCatalog.HasLocalizedText(profile.BehaviorKey, "es-AR") &&
                EnemyStudyCatalog.HasLocalizedText(profile.BehaviorKey, "en-US") &&
                EnemyStudyCatalog.HasLocalizedText(profile.BehaviorKey, "pt-BR"),
                $"Enemy behavior language keys are incomplete for '{profileId}'.");
            Assert(EnemyStudyCatalog.HasLocalizedText(profile.LanguageKey, "es-AR") &&
                EnemyStudyCatalog.HasLocalizedText(profile.LanguageKey, "en-US") &&
                EnemyStudyCatalog.HasLocalizedText(profile.LanguageKey, "pt-BR"),
                $"Enemy study language keys are incomplete for '{profileId}'.");
        }

        Assert(JsonSynapseAgent.TryValidateContentJson("{\"schemaVersion\":1}", out _),
            "The bounded content JSON validator rejected a valid object.");
        Assert(!JsonSynapseAgent.TryValidateContentJson("[]", out _),
            "The bounded content JSON validator accepted a non-object root.");
        Assert(!JsonSynapseAgent.TryValidateContentJson("{", out _),
            "The bounded content JSON validator accepted malformed JSON.");
        Assert(!JsonSynapseAgent.TryValidateContentJson(
                new string(' ', JsonSynapseRules.MaximumContentJsonCharacters + 1), out _),
            "The bounded content JSON validator accepted an oversized document.");
        Assert(JsonSynapseAgent.TryValidateContentJson(
                Godot.FileAccess.GetFileAsString(PathSystem.DefinitionsPath), out _),
            "The path definition JSON did not pass the shared safe validator.");

        var factory = new EnemyFactory();
        Assert(factory.LoadCatalog() == ExpectedEnemyProfileCount,
            "The factory did not load all 20 enemy profiles and seven bosses.");
        bool scenesPreloaded = false;
        for (int frame = 0; frame < 600 && !scenesPreloaded; frame++)
        {
            scenesPreloaded = true;
            foreach (string enemyId in factory.EnemyIds)
            {
                if (!factory.TryPreload(enemyId))
                    scenesPreloaded = false;
            }

            if (!scenesPreloaded)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        Assert(scenesPreloaded,
            "Enemy scene preloading did not complete before factory creation tests.");
        if (!scenesPreloaded)
        {
            factory.Dispose();
            GetTree().Quit(1);
            return;
        }
        TestCircleDirectionStability();
        string[] expectedBosses =
        {
            "boss_nightmare",
            "boss_breeder",
            "boss_reaper",
            "boss_nigredo",
            "boss_omnios",
            "boss_bringer_of_chaos",
            "boss_aegis_prime"
        };
        foreach (string bossId in expectedBosses)
            Assert(factory.GetData(bossId) is not null, $"Boss profile '{bossId}' was not loaded.");

        int createdCount = 0;
        foreach (string enemyId in factory.EnemyIds)
        {
            EnemyController? created = factory.Create(enemyId);
            Assert(created is not null, $"Enemy profile '{enemyId}' could not be created.");
            if (created is null)
                continue;

            Assert(created.GetEnemyId() == enemyId, $"Created profile ID mismatch for '{enemyId}'.");
            Assert(created.GetNodeOrNull<MovementComponent>("MovementComponent") is not null,
                $"Enemy profile '{enemyId}' did not receive its movement component.");
            MemoryComponent? memory = created.GetNodeOrNull<MemoryComponent>("MemoryComponent");
            Assert(memory is not null && memory.StudyDecision.HasStudyProfile,
                $"Enemy profile '{enemyId}' did not receive its deterministic study profile.");
            Assert(memory is not null && !string.IsNullOrWhiteSpace(memory.LocalizedStudySignal),
                $"Enemy profile '{enemyId}' did not resolve its localized study signal.");
            created.Free();
            createdCount++;
        }
        Assert(createdCount == ExpectedEnemyProfileCount,
            $"Not all {ExpectedEnemyProfileCount} catalog entries were creatable.");

        EnemyData? nightmareProfile = factory.GetData("boss_nightmare");
        Assert(nightmareProfile?.BossMechanic == "rapid_area_burst",
            "Nightmare's mechanic metadata was not loaded from the boss roster.");
        Assert(nightmareProfile?.Blood == "#A31F3A",
            "Nightmare's color profile was not loaded from the boss roster.");

        ShaderMaterial? toonMaterial = GD.Load<ShaderMaterial>(
            "res://Assets/Materials/ToonMaterial.tres");
        Assert(toonMaterial is not null, "The procedural enemy test could not load the Toon material.");
        if (toonMaterial is not null)
        {
            await AssertProceduralVisual(factory.GetData("predator_basic"), toonMaterial, "horde", 5);
            await AssertProceduralVisual(factory.GetData("elite_enforcer"), toonMaterial, "elite", 7);
            await AssertProceduralVisual(factory.GetData("boss_nightmare"), toonMaterial, "colossus", 7);
        }

        EnemyController? scorpion = factory.Create("giant_scorpion");
        Assert(scorpion is not null, "The giant scorpion could not be created.");
        IKSettings? scorpionIk = factory.GetData("giant_scorpion")?.IK;
        Assert(scorpionIk?.Segments == 8, "The scorpion IK metadata did not load from JSON.");
        if (scorpion is not null)
        {
            Assert(scorpion.GetEnemyId() == "giant_scorpion", "The scorpion ID was not configured.");
            Assert(Mathf.IsEqualApprox(scorpion.MaxHealth, 130.0f), "The scorpion health was not configured.");
            Assert(Mathf.IsEqualApprox(scorpion.AttackDamage, 22.0f), "The scorpion damage was not configured.");
            Assert(scorpion.MoveSpeed is >= 2.0f and <= 5.5f,
                "The scorpion's ABERRANT movement speed was outside its configured random range.");
            IKChain? chain = scorpion.GetNodeOrNull<IKChain>("tail_0");
            Assert(chain is not null, "The scorpion IK chain was not attached.");
            Assert(chain?.SegmentCount == 8, "The scorpion IK segment count was not loaded.");
            float firstSpeed = scorpion.MoveSpeed;
            float firstTurnRate = scorpion.RotationSpeed;
            scorpion.Free();

            EnemyController? repeatedScorpion = factory.Create("giant_scorpion");
            Assert(repeatedScorpion is not null &&
                Mathf.IsEqualApprox(repeatedScorpion.MoveSpeed, firstSpeed) &&
                Mathf.IsEqualApprox(repeatedScorpion.RotationSpeed, firstTurnRate),
                "The same enemy and movement profile did not resolve deterministic stats.");
            repeatedScorpion?.Free();
        }

        EnemyController? wolf = factory.Create("wolf");
        Assert(wolf is not null, "The wolf could not be created.");
        if (wolf is not null)
        {
            PredatorBehaviorController? behavior =
                wolf.GetNodeOrNull<PredatorBehaviorController>("PredatorBehaviorController");
            Assert(behavior is not null, "The wolf predator behavior was not attached.");
            Assert(behavior?.BehaviorTier == nameof(PredatorTier.Wolf),
                "The wolf behavior tier was not configured.");
            wolf.Free();
        }

        Assert(factory.Create("id_inexistente") is null,
            "An unknown enemy ID did not fail through the documented null result.");

        GD.Print(
            $"Enemy factory tests: {(_failures == 0 ? "PASS" : "FAIL")}; profiles={createdCount}; study_profiles=5.");
        factory.Dispose();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestStudyRules()
    {
        EnemyStudyDecision missing = EnemyStudyRules.Evaluate(
            false,
            false,
            false,
            false,
            new EnemyStudyBiasSnapshot(0, 0, 0, 0, 0, 0));
        Assert(!missing.HasStudyProfile && !missing.HasMovementProfile &&
            !missing.HasStudyObservation && !missing.HasLanguageMapping &&
            !missing.IsBiasThresholdMet && missing.SelectedBranch == EnemyStudyBranch.F,
            "Enemy study did not evaluate its five booleans or missing-profile rule.");

        EnemyStudyBiasSnapshot cBias = new(3, 2, 0, 0, 0, 0);
        EnemyStudyDecision cDecision = EnemyStudyRules.Evaluate(true, true, true, true, cBias);
        Assert(cDecision.HasStudyProfile && cDecision.HasMovementProfile &&
            cDecision.HasStudyObservation && cDecision.HasLanguageMapping &&
            cDecision.IsBiasThresholdMet && cDecision.BiasShare >= 0.60 &&
            cDecision.SelectedBranch == EnemyStudyBranch.C,
            "Enemy study did not evaluate its five booleans or accept the exact 60% threshold for branch C.");

        EnemyStudyDecision dDecision = EnemyStudyRules.Evaluate(
            true, true, true, true, new EnemyStudyBiasSnapshot(0, 0, 3, 2, 0, 0));
        Assert(dDecision.SelectedBranch == EnemyStudyBranch.D,
            "Enemy study did not select branch D.");
        EnemyStudyDecision fDecision = EnemyStudyRules.Evaluate(
            true, true, true, true, new EnemyStudyBiasSnapshot(0, 0, 0, 0, 3, 2));
        Assert(fDecision.SelectedBranch == EnemyStudyBranch.F,
            "Enemy study did not select branch F.");

        EnemyStudyDecision tieDecision = EnemyStudyRules.Evaluate(
            true, true, true, true, new EnemyStudyBiasSnapshot(3, 2, 3, 2, 3, 2));
        Assert(tieDecision.SelectedBranch == EnemyStudyBranch.C,
            "Enemy study branch ties did not prefer C over D and F.");

        EnemyStudyDecision belowThreshold = EnemyStudyRules.Evaluate(
            true, true, true, true, new EnemyStudyBiasSnapshot(2, 2, 0, 0, 0, 0));
        Assert(!belowThreshold.IsBiasThresholdMet &&
            belowThreshold.SelectedBranch == EnemyStudyBranch.C,
            "Enemy study selected a bias below 60%.");

        EnemyStudyDecision languageFallback = EnemyStudyRules.Evaluate(
            true, true, true, false, cBias);
        Assert(!languageFallback.HasLanguageMapping &&
            languageFallback.SelectedBranch == EnemyStudyBranch.D &&
            languageFallback.AppliedRule == EnemyStudyRule.MissingLanguage,
            "Enemy study did not apply its language fallback rule.");
    }

    private void TestCircleDirectionStability()
    {
        var first = new MovementComponent();
        var repeated = new MovementComponent();
        var profile = new MovementProfile
        {
            Id = "deterministic_circle",
            Speed = 100.0f,
            TurnRate = 1.0f,
            Aggression = 5,
            Stability = 8,
            Circle = true,
            Pause = MovementPause.None
        };
        first.SetProfile(profile);
        repeated.SetProfile(new MovementProfile
        {
            Id = profile.Id,
            Speed = profile.Speed,
            TurnRate = profile.TurnRate,
            Aggression = profile.Aggression,
            Stability = profile.Stability,
            Circle = true,
            Pause = MovementPause.None
        });
        Assert(first.GetCircleDirection() == repeated.GetCircleDirection(),
            "The same enemy movement profile did not resolve a stable circle direction.");

        first.SetStableId(1);
        repeated.SetStableId(2);
        Assert(first.GetCircleDirection() == -1.0f &&
               repeated.GetCircleDirection() == 1.0f,
            "Stable spawn IDs did not produce deterministic opposing circle directions.");
        first.Free();
        repeated.Free();
    }

    private void TestPathRules()
    {
        PathDecision initial = PathSystemRules.Evaluate(
            true, true, PathType.None, 0, 4, new PathBiasSnapshot(0, 0, 0, 0, 0, 0));
        Assert(initial.HasValidDefinitions && initial.HasValidProgress &&
            !initial.HasChosenPath && initial.HasCoreCapacity &&
            !initial.IsBiasThresholdMet && initial.SelectedBranch == PathDecisionBranch.C,
            "Path rules did not produce the deterministic initial decision.");

        PathDecision cDecision = PathSystemRules.Evaluate(
            true, true, PathType.None, 0, 4, new PathBiasSnapshot(3, 2, 0, 0, 0, 0));
        Assert(cDecision.HasValidDefinitions && cDecision.HasValidProgress &&
            !cDecision.HasChosenPath && cDecision.HasCoreCapacity &&
            cDecision.IsBiasThresholdMet && cDecision.BiasShare >= 0.60 &&
            cDecision.SelectedBranch == PathDecisionBranch.C,
            "Path rules did not accept the 60% threshold for branch C.");

        PathDecision dDecision = PathSystemRules.Evaluate(
            true, true, PathType.None, 0, 4, new PathBiasSnapshot(0, 0, 3, 2, 0, 0));
        Assert(dDecision.SelectedBranch == PathDecisionBranch.D,
            "Path rules did not select branch D.");
        PathDecision fDecision = PathSystemRules.Evaluate(
            true, true, PathType.None, 0, 4, new PathBiasSnapshot(0, 0, 0, 0, 3, 2));
        Assert(fDecision.SelectedBranch == PathDecisionBranch.F,
            "Path rules did not select branch F.");

        PathDecision tieDecision = PathSystemRules.Evaluate(
            true, true, PathType.None, 0, 4, new PathBiasSnapshot(3, 2, 3, 2, 3, 2));
        Assert(tieDecision.SelectedBranch == PathDecisionBranch.C,
            "Path rule ties did not prefer C over D and F.");

        PathDecision recovered = PathSystemRules.Evaluate(
            true, false, PathType.White, 1, 3, new PathBiasSnapshot(0, 0, 0, 0, 0, 0));
        Assert(!recovered.HasValidProgress &&
            recovered.SelectedBranch == PathDecisionBranch.D &&
            recovered.AppliedRule == PathDecisionRule.ProgressRecovery,
            "Path rules did not select the recovery branch for invalid progress.");

        PathDecision grey = PathSystemRules.Evaluate(
            true, true, PathType.Grey, 2, 3, new PathBiasSnapshot(0, 0, 0, 0, 0, 0));
        Assert(grey.SelectedBranch == PathDecisionBranch.F &&
            grey.AppliedRule == PathDecisionRule.GreyPathUnlocked,
            "The Grey path was not mapped to branch F.");
    }

    private void Assert(bool condition, string message)
    {
        if (!condition)
        {
            _failures++;
            GD.PushError(message);
        }
    }

    private async System.Threading.Tasks.Task AssertProceduralVisual(
        EnemyData? data,
        ShaderMaterial material,
        string expectedArchetype,
        int expectedPartCount)
    {
        if (data is null)
        {
            Assert(false, $"Procedural visual profile '{expectedArchetype}' is missing.");
            return;
        }

        var visual = new ProceduralEnemyVisualBinder { ToonMaterial = material };
        visual.Configure(data);
        GetTree().Root.AddChild(visual);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Assert(visual.Archetype == expectedArchetype,
            $"Enemy visual archetype for '{data.Id}' was not '{expectedArchetype}'.");
        Assert(visual.GetChildCount() == expectedPartCount,
            $"Enemy visual '{data.Id}' did not generate {expectedPartCount} primitive parts.");
        visual.QueueFree();
    }
}
