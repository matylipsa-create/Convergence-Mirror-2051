using System;
using System.Linq;
using ConquerOfDarkness.Data;
using ConquerOfDarkness.Equipment;
using ConquerOfDarkness.World;
using ConquerOfDarkness.Modes.PvPvE;
using Godot;
using Sinerys.Vision.Modes.Horde;

namespace Sinerys.Vision.Tests;

public partial class GameModesGapsTestRunner : Node
{
    private int _passed;
    private int _failed;

    public override void _Ready()
    {
        GD.Print("=== GAME MODES GAPS TESTS ===");

        RunTest("MatchDirector initial state", TestMatchDirector_InitialState);
        RunTest("MatchDirector register death", TestMatchDirector_RegisterDeath);
        RunTest("MatchDirector disconnect does not add artificial deaths", TestMatchDirector_Disconnect);
        RunTest("MatchDirector final phase by deaths", TestMatchDirector_FinalPhaseByDeaths);
        RunTest("MatchDirector final phase by alive players", TestMatchDirector_FinalPhaseByAlive);
        RunTest("MatchDirector battlefield shrink", TestMatchDirector_ShrinkProgress);
        RunTest("Multiverse initial state", TestMultiverse_InitialState);
        RunTest("Multiverse advances biome", TestMultiverse_AdvanceBiome);
        RunTest("Multiverse cycles all biomes", TestMultiverse_AllBiomes);
        RunTest("Multiverse rejects invalid biome", TestMultiverse_SetBiome_Invalid);
        RunTest("Horde Jinete special wave", TestHorde_JineteWave);
        RunTest("Horde Ommnios special wave", TestHorde_OmmniosWave);
        RunTest("Horde miniboss interval and exclusions", TestHorde_MiniBossWaves);
        RunTest("Uber horde scaling follows wave milestones", TestUberHordeScaling);
        RunTest("A.E.G.I.S. catalog defines seven complete sets", TestAegisCatalog);
        RunTest("A.E.G.I.S. Unleashed enforces duration and cooldown", TestAegisUnleashed);
        RunTest("Zone assessment clamps valid inputs and rejects invalid values", TestZoneAssessment);
        RunTest("Breach catalog and containment are canonical and idempotent", TestBreachContainment);
        RunTest("Act Two requires all breaches, Omnios and explicit cinematic", TestActTransition);

        GD.Print($"=== RESULT: {_passed} passed / {_failed} failed ===");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private void TestMatchDirector_InitialState()
    {
        PvPvEMatchDirector director = CreateMatchDirector();
        try
        {
            MatchState state = director.GetState();
            Assert(director.MaxPlayers == 16, "Default MaxPlayers must be 16.");
            Assert(state.AlivePlayers == 16, "Initial AlivePlayers must be 16.");
            Assert(state.CurrentDeaths == 0, "Initial CurrentDeaths must be zero.");
            Assert(!state.FinalPhaseTriggered, "Final phase must not start initially.");
        }
        finally
        {
            director.Free();
        }
    }

    private void TestMatchDirector_RegisterDeath()
    {
        PvPvEMatchDirector director = CreateMatchDirector();
        try
        {
            for (int index = 0; index < 5; index++)
            {
                Assert(director.RegisterDeath(), $"Death {index + 1} was rejected.");
            }

            MatchState state = director.GetState();
            Assert(state.CurrentDeaths == 5, "Expected five recorded deaths.");
            Assert(state.AlivePlayers == 11, "Expected eleven remaining players.");
        }
        finally
        {
            director.Free();
        }
    }

    private void TestMatchDirector_Disconnect()
    {
        PvPvEMatchDirector director = CreateMatchDirector();
        try
        {
            Assert(director.RegisterDisconnect(42), "Disconnect was rejected.");
            Assert(!director.RegisterDisconnect(42), "Duplicate disconnect was counted twice.");
            MatchState state = director.GetState();
            Assert(state.CurrentDeaths == 0, "Disconnect must not add artificial deaths.");
            Assert(state.AlivePlayers == 15, "Disconnect should remove one living participant.");
        }
        finally
        {
            director.Free();
        }
    }

    private void TestMatchDirector_FinalPhaseByDeaths()
    {
        PvPvEMatchDirector director = CreateMatchDirector(maxPlayers: 100, finalPhaseThreshold: 0);
        try
        {
            for (int index = 0; index < 100; index++)
            {
                Assert(director.RegisterDeath(), $"Death {index + 1} was rejected.");
            }

            MatchState state = director.GetState();
            Assert(state.CurrentDeaths == 100, "Expected 100 recorded deaths.");
            Assert(state.FinalPhaseTriggered, "Final phase did not trigger at 100 deaths.");
        }
        finally
        {
            director.Free();
        }
    }

    private void TestMatchDirector_FinalPhaseByAlive()
    {
        PvPvEMatchDirector director = CreateMatchDirector(
            maxPlayers: 5,
            finalPhaseThreshold: 4);
        try
        {
            Assert(director.RegisterDeath(), "Death was rejected.");
            MatchState state = director.GetState();
            Assert(state.AlivePlayers == 4, "Expected four players to remain alive.");
            Assert(state.FinalPhaseTriggered, "Final phase did not trigger at the alive threshold.");
        }
        finally
        {
            director.Free();
        }
    }

    private void TestMatchDirector_ShrinkProgress()
    {
        PvPvEMatchDirector director = CreateMatchDirector(maxDeaths: 1);
        try
        {
            float initialRadius = director.CurrentBattlefieldRadius;
            Assert(director.RegisterDeath(), "Death was rejected.");
            Assert(director.FinalPhaseTriggered, "Final phase did not start.");

            director._Process(1.0);

            MatchState state = director.GetState();
            Assert(
                state.BattlefieldRadius < initialRadius,
                $"Battlefield radius did not shrink ({initialRadius} -> {state.BattlefieldRadius}).");
        }
        finally
        {
            director.Free();
        }
    }

    private void TestMultiverse_InitialState()
    {
        PvPvEMultiverseManager manager = CreateMultiverseManager();
        try
        {
            Assert(
                manager.CurrentBiome == PvPvEBiome.GenevaRuins,
                $"Expected GenevaRuins, got {manager.CurrentBiome}.");
        }
        finally
        {
            manager.Free();
        }

    }

    private void TestMultiverse_AdvanceBiome()
    {
        PvPvEMultiverseManager manager = CreateMultiverseManager();
        try
        {
            manager.AdvanceBiome();
            Assert(manager.CurrentBiome == PvPvEBiome.Tunnels, "Expected Tunnels after one advance.");
        }
        finally
        {
            manager.Free();
        }
    }

    private void TestMultiverse_AllBiomes()
    {
        PvPvEMultiverseManager manager = CreateMultiverseManager();
        try
        {
            Assert(PvPvEMultiverseManager.AllBiomes.Count == 5, "Expected exactly five biomes.");
            for (int index = 0; index < PvPvEMultiverseManager.AllBiomes.Count; index++)
            {
                manager.AdvanceBiome();
            }

            Assert(
                manager.CurrentBiome == PvPvEBiome.GenevaRuins,
                "Five biome advances should return to GenevaRuins.");
        }
        finally
        {
            manager.Free();
        }
    }

    private void TestMultiverse_SetBiome_Invalid()
    {
        PvPvEMultiverseManager manager = CreateMultiverseManager();
        try
        {
            AssertThrows<ArgumentOutOfRangeException>(
                () => manager.SetBiome((PvPvEBiome)int.MaxValue),
                "An invalid biome value was accepted.");
        }
        finally
        {
            manager.Free();
        }
    }

    private static void TestHorde_JineteWave()
    {
        AssertSpecialWave(250, "JineteSpawn");
    }

    private static void TestHorde_OmmniosWave()
    {
        AssertSpecialWave(1000, "OmmniosSpawn");
    }

    private static void TestHorde_MiniBossWaves()
    {
        AssertSpecialWave(10, "MiniBossSpawn");
        AssertSpecialWave(240, "MiniBossSpawn");
        Assert(
            !HordeModeExtensions.TryGetSpecialWaveEvent(250, out _),
            "Wave 250 must not also be classified as a miniboss.");
        Assert(
            !HordeModeExtensions.TryGetSpecialWaveEvent(1000, out _),
            "Wave 1000 must not also be classified as a miniboss.");
        Assert(
            !HordeModeExtensions.TryGetSpecialWaveEvent(11, out _),
            "A non-milestone wave must not emit a special event.");
    }

    private static void TestUberHordeScaling()
    {
        UberHordeScalingSystem scaling = new();

        scaling.CurrentWave = 49;
        Assert(Mathf.IsEqualApprox(scaling.GetAggressivenessMultiplier(), 1.0f),
            "Aggressiveness must not increase before wave 50.");

        scaling.CurrentWave = 50;
        Assert(Mathf.IsEqualApprox(scaling.GetAggressivenessMultiplier(), 1.015f),
            "Wave 50 must apply one 1.5% scaling step.");

        scaling.CurrentWave = 200;
        Assert(scaling.IsUberJineteWave(), "Wave 200 must be an Uber Jinete milestone.");
        Assert(!scaling.IsUberOmmniosWave(), "Omnios must not be active before wave 1000.");

        scaling.CurrentWave = HordeModeController.MaximumWave;
        Assert(scaling.IsUberJineteWave(), "Wave 1000 must retain the Jinete milestone classification.");
        Assert(scaling.IsUberOmmniosWave(), "Wave 1000 must activate the Uber Omnios condition.");
    }

    private void TestAegisCatalog()
    {
        Assert(AegisCustomizationManager.AllSets.Count == 7, "Expected seven A.E.G.I.S. sets.");
        foreach (AegisSetDefinition set in AegisCustomizationManager.AllSets)
            Assert(set.Pieces.Count == 7, $"{set.DisplayName} does not define seven slots.");

        Assert(AegisCustomizationManager.GetMilestone(1) == 0, "One piece must not grant a milestone.");
        Assert(AegisCustomizationManager.GetMilestone(2) == 2, "Two pieces must grant milestone 2.");
        Assert(AegisCustomizationManager.GetMilestone(4) == 4, "Four pieces must grant milestone 4.");
        Assert(AegisCustomizationManager.GetMilestone(7) == 7, "Seven pieces must grant milestone 7.");

        AegisCustomizationManager manager = new();
        AddChild(manager);
        try
        {
            AegisSetDefinition exodia = AegisCustomizationManager.GetSet(AegisArchetype.Exodia);
            foreach ((AegisCustomizationSlot slot, string pieceId) in exodia.Pieces)
                Assert(manager.TryEquip(slot, pieceId), $"Could not equip Exodia slot {slot}.");

            Assert(manager.CompatiblePieceCount == 7, "Compatible piece count should be seven.");
            Assert(!manager.TryEquip(AegisCustomizationSlot.Arms, "unlocked_but_incompatible"),
                "An incompatible piece was accepted.");
            Assert(manager.TrySelectSet(AegisArchetype.Nightmare), "Nightmare set selection failed.");
            AegisSetDefinition nightmare = AegisCustomizationManager.GetSet(AegisArchetype.Nightmare);
            string nightmareArms = nightmare.Pieces[AegisCustomizationSlot.Arms];
            Assert(!manager.TryEquip(AegisCustomizationSlot.Arms, nightmareArms),
                "A locked Nightmare piece was equipped.");
            Assert(manager.TryUnlockPiece(nightmareArms), "A valid piece could not be unlocked.");
            Assert(manager.TryEquip(AegisCustomizationSlot.Arms, nightmareArms),
                "An unlocked compatible piece could not be equipped.");

            PlayerProgressData progress = new();
            manager.SaveProgress(progress);
            DeserializationResult<PlayerProgressData> serializedProgress =
                PlayerProgressData.TryDeserialize(progress.Serialize());
            Assert(serializedProgress.Success && serializedProgress.Data is not null,
                $"Saved A.E.G.I.S. progress could not deserialize: {serializedProgress.ErrorMessage}");
            AegisCustomizationManager restored = new();
            AddChild(restored);
            try
            {
                restored.LoadProgress(serializedProgress.Data!);
                Assert(restored.CurrentArchetype == AegisArchetype.Nightmare,
                    "Selected archetype did not persist.");
                Assert(restored.EquippedPieces[AegisCustomizationSlot.Arms] == nightmareArms,
                    "Equipped piece did not persist.");
                Assert(restored.UnlockedPieces.Contains(nightmareArms),
                    "Unlocked piece did not persist.");
            }
            finally
            {
                restored.Free();
            }
        }
        finally
        {
            manager.Free();
        }

        AegisCoreSystem core = new();
        AddChild(core);
        try
        {
            PlayerProgressData progress = new();
            Assert(core.TrySetCoreProfile(MutagenType.ReversoMutagen),
                "Core rejected a valid mutagen profile.");
            core.SaveProgress(progress);
            AegisCoreSystem restored = new();
            AddChild(restored);
            try
            {
                restored.LoadProgress(progress);
                Assert(restored.CoreProfile == MutagenType.ReversoMutagen,
                    "Core profile did not round-trip through progress data.");
            }
            finally
            {
                restored.Free();
            }
        }
        finally
        {
            core.Free();
        }
    }

    private void TestAegisUnleashed()
    {
        AegisUnleashedSystem system = new();
        AddChild(system);
        try
        {
            Assert(system.TryActivate(AegisUnleashedMode.Mechanical, inCombat: true),
                "Mechanical Unleashed did not activate in combat.");
            Assert(!system.TryActivate(AegisUnleashedMode.MetalAndFlesh, inCombat: true),
                "A second Unleashed mode activated concurrently.");

            system._Process(15.0);
            Assert(!system.IsActive, "Unleashed remained active past its duration.");
            Assert(Mathf.IsEqualApprox(system.CooldownRemaining, 45.0f),
                "Cooldown did not begin at the end of activation.");
            Assert(!system.TryActivate(AegisUnleashedMode.MetalAndFlesh, inCombat: true),
                "Unleashed activated during cooldown.");

            system._Process(45.0);
            Assert(system.TryActivate(AegisUnleashedMode.MetalAndFlesh, inCombat: true),
                "Unleashed did not reactivate after cooldown.");
        }
        finally
        {
            system.Free();
        }
    }

    private static void TestZoneAssessment()
    {
        ZoneAssessment assessment = ZoneManager.Calculate(
            AegisZoneLevel.PrimaryBreach,
            baseEfficiency: 0.8f,
            baseGlitchLevel: 20.0f);
        Assert(Mathf.IsEqualApprox(assessment.AegisEfficiency, 0.32f),
            "Primary breach efficiency multiplier is incorrect.");
        Assert(Mathf.IsEqualApprox(assessment.SystemGlitchLevel, 80.0f),
            "Primary breach minimum glitch level is incorrect.");
        AssertThrows<ArgumentOutOfRangeException>(
            () => ZoneManager.Calculate(AegisZoneLevel.Safe, float.NaN, 0.0f),
            "Non-finite zone efficiency was accepted.");
    }

    private void TestBreachContainment()
    {
        (string Id, JineteDominante Rider)[] expected =
        {
            ("geneva_cern", JineteDominante.Reverso),
            ("mariana_trench", JineteDominante.Reaper),
            ("amazon", JineteDominante.Breeders),
            ("alps", JineteDominante.Nightmare),
            ("south_atlantic", JineteDominante.Reaper),
            ("himalayas", JineteDominante.Nightmare),
            ("sahara", JineteDominante.Breeders),
            ("siberia", JineteDominante.Reaper),
            ("andes", JineteDominante.Breeders),
            ("antarctica", JineteDominante.Nightmare)
        };
        Assert(BreachContainmentManager.AllBreaches.Count == expected.Length,
            "Breach catalog must contain ten locations.");
        foreach ((string id, JineteDominante rider) in expected)
            Assert(BreachContainmentManager.GetBreach(id).DominantRider == rider,
                $"Canonical rider mismatch for '{id}'.");

        BreachContainmentManager manager = new();
        AddChild(manager);
        try
        {
            Assert(manager.TryBeginEncounter("geneva_cern", false, false, 47, out JineteDominante rider),
                "Canonical breach encounter did not begin.");
            Assert(rider == JineteDominante.Reverso, "Geneva must use Reverso in campaign mode.");
            Assert(!manager.TryContainActiveBreach(JineteDominante.Nightmare),
                "A defeat by the wrong rider contained the breach.");
            Assert(manager.TryContainActiveBreach(JineteDominante.Reverso),
                "The active rider could not contain the breach.");
            Assert(!manager.TryContainActiveBreach(JineteDominante.Reverso),
                "A duplicate defeat changed breach progress.");
        }
        finally
        {
            manager.Free();
        }

        BreachContainmentManager firstAdaptive = new();
        BreachContainmentManager secondAdaptive = new();
        AddChild(firstAdaptive);
        AddChild(secondAdaptive);
        try
        {
            Assert(firstAdaptive.TryBeginEncounter(
                "geneva_cern", true, true, 2051, out JineteDominante firstRider),
                "First adaptive encounter did not begin.");
            Assert(secondAdaptive.TryBeginEncounter(
                "geneva_cern", true, true, 2051, out JineteDominante secondRider),
                "Second adaptive encounter did not begin.");
            Assert(firstRider == secondRider, "EVOLIS selection was not reproducible for the same seed.");
            Assert(!firstAdaptive.TryBeginEncounter(
                "amazon", true, false, 2052, out _),
                "A second encounter started while another was active.");
        }
        finally
        {
            firstAdaptive.Free();
            secondAdaptive.Free();
        }
    }

    private void TestActTransition()
    {
        ActTransitionManager manager = new();
        BreachContainmentManager breaches = new();
        AddChild(manager);
        AddChild(breaches);
        manager.BindBreachManager(breaches);
        try
        {
            foreach (BreachDefinition breach in BreachContainmentManager.AllBreaches)
            {
                Assert(breaches.TryBeginEncounter(
                    breach.Id, false, false, 0, out JineteDominante rider),
                    $"Could not begin encounter for '{breach.Id}'.");
                Assert(breaches.TryContainActiveBreach(rider),
                    $"Could not contain '{breach.Id}'.");
            }

            Assert(!manager.IsActTwoAvailable, "Act Two became available before Omnios was defeated.");
            Assert(manager.RecordOmniosFusionDefeated(), "Omnios defeat was not recorded.");
            Assert(manager.IsActTwoAvailable, "Act Two requirements were not recognized.");
            Assert(!manager.TryStartActTwo(cinematicConfirmed: false),
                "Act Two started without cinematic confirmation.");
            Assert(manager.TryStartActTwo(cinematicConfirmed: true),
                "Act Two did not start after explicit cinematic confirmation.");
            Assert(!manager.TryStartActTwo(cinematicConfirmed: true),
                "Act Two transition was not idempotent.");
        }
        finally
        {
            manager.Free();
            breaches.Free();
        }
    }

    private PvPvEMatchDirector CreateMatchDirector(
        int maxPlayers = 16,
        int maxDeaths = 100,
        int finalPhaseThreshold = 4)
    {
        var director = new PvPvEMatchDirector
        {
            MaxPlayers = maxPlayers,
            MaxDeaths = maxDeaths,
            FinalPhaseThreshold = finalPhaseThreshold
        };
        AddChild(director);
        return director;
    }

    private PvPvEMultiverseManager CreateMultiverseManager()
    {
        var manager = new PvPvEMultiverseManager();
        AddChild(manager);
        return manager;
    }

    private static void AssertSpecialWave(int wave, string expectedEventId)
    {
        Assert(
            HordeModeExtensions.TryGetSpecialWaveEvent(wave, out string actualEventId),
            $"Wave {wave} was not recognized as a special wave.");
        Assert(
            actualEventId == expectedEventId,
            $"Wave {wave} expected {expectedEventId}, got {actualEventId}.");
    }

    private void RunTest(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            GD.Print($"[PASS] {name}");
        }
        catch (Exception exception)
        {
            _failed++;
            GD.PrintErr($"[FAIL] {name}: {exception}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertThrows<TException>(Action action, string message)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException(message);
    }
}
