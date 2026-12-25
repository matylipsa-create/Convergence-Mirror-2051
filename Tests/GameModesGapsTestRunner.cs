using System;
using System.Collections.Generic;
using Convergence.Combat;
using ConquerOfDarkness.Modes.PvPvE;
using Godot;
using Sinerys.Vision.Modes.Horde;
using Convergence.Modes.Horde;
using Convergence.Progression;
using Convergence.Systems;
using Sinerys.Core.Persistence;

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
        RunTest("MatchDirector rage quit penalty", TestMatchDirector_RageQuitPenalty);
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
        RunTest("Mode progression grants skills", TestModeProgression);
        RunTest("Four-hour world event scheduler", TestWorldEventScheduler);
        RunTest("Horde director rotates arenas", TestHordeDirector);
        RunTest("AEGIS contracts evaluate and talkback", TestAegisContracts);
        RunTest("Loot set bonuses and crafting", TestLootSetContracts);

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

    private void TestMatchDirector_RageQuitPenalty()
    {
        PvPvEMatchDirector director = CreateMatchDirector();
        try
        {
            Assert(director.RegisterRageQuit(), "Rage quit was rejected.");
            MatchState state = director.GetState();
            Assert(state.CurrentDeaths == 25, "Rage quit should add 25 deaths.");
            Assert(state.AlivePlayers == 15, "Rage quit should remove one living player.");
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

    private static void TestModeProgression()
    {
        var profile = new Sinerys.Core.Persistence.PlayerProfileSaveData();
        var progression = new ModeProgressionSystem(profile, null);
        Assert(progression.TryGrantExperience(ProgressionSource.Horde, 1250),
            "Horde XP was not granted to the unified profile.");
        Assert(progression.Profile.Level == 2 &&
               progression.Profile.Experience == 250 &&
               progression.Profile.SkillPoints == 1,
            "Unified profile did not level and grant a skill point.");
        Assert(progression.TrySpendSkillPoint("horde_pressure"),
            "Unified skill point could not be spent.");

        Assert(progression.TryAcquireWeapon("rifle_mirror", 1),
            "Weapon could not be acquired.");
        Assert(progression.TryAcquireSetPiece("mirror_guard_core", 1),
            "Set piece could not be acquired.");
        Assert(progression.TryEquipWeapon("rifle_mirror"),
            "Weapon could not be equipped.");
        Assert(progression.TryEquipGambit("aegis:defend_pilot"),
            "Gambit could not be equipped.");

        Assert(progression.HasSkill("horde_pressure"),
            "Skill acquired in Horde was not in the shared profile.");
        Assert(progression.HasWeapon("rifle_mirror") &&
               progression.Profile.EquippedWeapons.Contains("rifle_mirror"),
            "Weapon acquired in Horde was not available to all modes.");
        Assert(progression.HasSetPiece("mirror_guard_core"),
            "Set piece acquired in Horde was not available to all modes.");
        Assert(progression.Profile.EquippedGambits.Contains("aegis:defend_pilot"),
            "Gambit equipped in Horde was not available to all modes.");
    }

    private static void TestWorldEventScheduler()
    {
        var state = new WorldEventSaveData();
        var scheduler = new WorldEventScheduler();
        WorldEventSnapshot initial = scheduler.Evaluate(state, 100);
        long expectedNext = WorldEventScheduler.GetNextHostLocalBoundaryUnixSeconds(100);
        Assert(initial.IsActive == false && initial.BossId == "" &&
               initial.NextUnixSeconds == expectedNext &&
               expectedNext > 100 &&
               TimeZoneInfo.ConvertTimeFromUtc(
                   DateTimeOffset.FromUnixTimeSeconds(expectedNext).UtcDateTime,
                   TimeZoneInfo.Local).Hour % WorldEventScheduler.HostEventIntervalHours == 0,
            "World event did not schedule on a future host-local four-hour boundary.");

        WorldEventSnapshot opened = scheduler.Evaluate(state, initial.NextUnixSeconds);
        Assert(opened.IsActive && opened.BossId == "world_boss:mirror_horde",
            "Four-hour world boss did not open.");
        Assert(state.NextEventUnixSeconds > initial.NextUnixSeconds &&
               TimeZoneInfo.ConvertTimeFromUtc(
                   DateTimeOffset.FromUnixTimeSeconds(state.NextEventUnixSeconds).UtcDateTime,
                   TimeZoneInfo.Local).Hour % WorldEventScheduler.HostEventIntervalHours == 0,
            "Recurring world boss event did not retain the host-local schedule.");
        scheduler.CloseActiveWorldBoss(state);
        Assert(!state.WorldBossActive && state.WorldBossHealthPercent == 100,
            "World boss close did not reset state.");
    }

    private static void TestHordeDirector()
    {
        var director = new HordeCampaignDirector();
        Assert(director.BuildPlan(1).TargetActiveEnemies == 50,
            "Horde director target must start at 50 enemies.");
        Assert(director.GetArenaId(1) == director.GetArenaId(4),
            "Arena must not rotate between waves 1 and 4.");
        Assert(director.GetArenaId(5) != director.GetArenaId(1),
            "Arena did not rotate after four waves.");
        Assert(director.GetSendaIndex(8) == 2,
            "Seven-campaign-senda indexing is incorrect.");
        Assert(director.BuildPlan(8).SendaIndex == 2,
            "Horde wave plan did not include its campaign senda.");
    }

    private static void TestAegisContracts()
    {
        var aegis = new AegisContract();
        Assert(aegis.SetControlMode(AegisControlMode.PlayerFusion),
            "AEGIS fusion mode could not be selected.");
        Assert(aegis.EquipGambit("aegis:defend_pilot"),
            "AEGIS gambit could not be equipped.");

        AegisTalkback talkback = aegis.CreateTalkback(
            aegis.Evaluate(new AegisTacticalContext(
                0.20f, 0.60f, 8.0f, true, false)));
        Assert(talkback.Category == "fusion" &&
               talkback.GambitId == "aegis:defend_pilot",
            "AEGIS fusion talkback or tactical evaluation is incorrect.");
    }

    private static void TestLootSetContracts()
    {
        var profile = new Sinerys.Core.Persistence.PlayerProfileSaveData();
        var loot = new LootSetSystem(profile);
        loot.Add(new LootDrop("mirror_core", "core", 1, 1));
        Assert(loot.Inventory.Count == 1 && loot.Inventory["mirror_core"] == 1,
            "Loot drop was not added.");

        SetBonus[] mirrorBonuses = LootSetSystem.GetSetBonuses("mirror_guard");
        Assert(mirrorBonuses.Length == 2 &&
               mirrorBonuses[0].RequiredPieces == 2 &&
               mirrorBonuses[1].RequiredPieces == 4,
            "Mirror Guard set bonuses are incomplete.");
        Assert(loot.TryCraft("mirror_guard_plate",
                   new Dictionary<string, int> { ["mirror_core"] = 1 }),
            "Loot crafting rule rejected valid costs.");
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
