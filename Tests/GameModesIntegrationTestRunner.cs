using System;
using System.Threading.Tasks;
using ConquerOfDarkness.Core;
using ConquerOfDarkness.Contracts;
using Convergence.Binders;
using Convergence.Combat;
using Convergence.Modes.Horde;
using Convergence.Systems;
using Godot;
using Sinerys.Core.Persistence;
using Sinerys.Systems;
using Sinerys.Vision.Modes.Horde;
using Sinerys.Vision.Modes.PvPvE;
using Sinerys.Vision.World;

namespace ConquerOfDarkness.Tests;

public partial class GameModesIntegrationTestRunner : Node
{
    private const int ExpectedHordePrewarmedEnemies = 12;
    private int _failures;
    private int _tests;
    private string _testFilter = string.Empty;
    private bool _runLeakCut;

    private readonly record struct LeakCounts(long Objects, long Resources, long Nodes);

    public override void _Ready()
    {
        foreach (string argument in OS.GetCmdlineUserArgs())
        {
            if (argument.StartsWith("--only=", StringComparison.Ordinal))
                _testFilter = argument.Substring("--only=".Length);
            else if (string.Equals(argument, "--leak-cut", StringComparison.Ordinal))
                _runLeakCut = true;
        }

        Callable.From(RunTests).CallDeferred();
    }

    private async void RunTests()
    {
        if (_runLeakCut)
        {
            await RunLeakCutAsync();
            return;
        }

        const string savePath = "user://savegame_slot_1.json";
        bool hadSavedGame = Godot.FileAccess.FileExists(savePath);
        string savedGame = ReadUserFile(savePath, hadSavedGame);

        await RunTestAsync("Horde manager forwards wave events", TestHordeEvents);
        RunTest("Campaign and Horde share encounter profiles", TestEncounterProfiles);
        RunTest("Horde score curve and wave-100 milestone are configured", TestHordeMilestone);
        RunTest("Campaign and Horde share closed passage geometry", TestSharedPassageGeometry);
        RunTest("Boss countdown timing resolves at T-minus five", TestBossCountdownSchedule);
        RunTest("Encounter retry reset preserves persistent flags", TestEncounterRetryReset);
        RunTest("Environment rules resolve deterministic branches and bias", TestEnvironmentRules);
        RunTest("Terrain visual is radius-limited without changing collision", TestTerrainVisualRadius);
        RunTest("Tactical commands use shared gameplay actions", TestSharedGameplayActions);

        await ToSignal(GetTree().CreateTimer(0.75), SceneTreeTimer.SignalName.Timeout);
        RestoreUserFile(savePath, hadSavedGame, savedGame);
        if (_tests == 0)
        {
            GD.PushError($"[FAIL] No integration tests matched '{_testFilter}'.");
            GetTree().Quit(1);
            return;
        }

        long objectsBeforeCollection = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        long resourcesBeforeCollection = (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
        long nodesBeforeCollection = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long objectsAfterCollection = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        long resourcesAfterCollection = (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
        long nodesAfterCollection = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        GD.Print(
            $"[LeakAudit] Runner teardown ObjectCount={objectsBeforeCollection}->{objectsAfterCollection} " +
            $"(delta {objectsAfterCollection - objectsBeforeCollection}); " +
            $"ObjectResourceCount={resourcesBeforeCollection}->{resourcesAfterCollection} " +
            $"(delta {resourcesAfterCollection - resourcesBeforeCollection}); " +
            $"ObjectNodeCount={nodesBeforeCollection}->{nodesAfterCollection} " +
            $"(delta {nodesAfterCollection - nodesBeforeCollection}).");
        GD.Print($"Game mode integration tests: {_tests - _failures}/{_tests} passed.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task RunLeakCutAsync()
    {
        LeakCounts boot = CaptureLeakCounts();
        PrintLeakCounts("boot", boot);

        LeakCounts beforeFactory = CaptureLeakCounts();
        using (var factory = new EnemyFactory())
            factory.LoadEnemyCatalog();
        CollectManagedGarbage();
        PrintLeakDelta("EnemyFactory", beforeFactory, CaptureLeakCounts());

        HordeModeController? horde = null;
        PackedScene? hordeScene = null;
        LeakCounts beforeHorde = CaptureLeakCounts();
        try
        {
            hordeScene = ResourceLoader.Load<PackedScene>(
                "res://Scenes/Modes/Horde/HordeCamp.tscn")
                ?? throw new InvalidOperationException("HordeCamp scene could not be loaded.");
            horde = hordeScene.Instantiate<HordeModeController>();
            AddChild(horde);

            await horde.PrepareForSceneExitAsync();
            horde.Free();
            horde = null;
            hordeScene = null;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            CollectManagedGarbage();
        }
        catch (Exception exception)
        {
            _failures++;
            GD.PushError($"[LeakCut] Horde teardown failed: {exception}");
        }
        finally
        {
            if (horde is not null)
            {
                await horde.PrepareForSceneExitAsync();
                horde.Free();
            }
        }

        PrintLeakDelta("Horde/no-prewarm", beforeHorde, CaptureLeakCounts());
        PrintLeakCounts("exit-before-quit", CaptureLeakCounts());
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static LeakCounts CaptureLeakCounts() =>
        new(
            (long)Performance.GetMonitor(Performance.Monitor.ObjectCount),
            (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount),
            (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount));

    private static void CollectManagedGarbage()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    private static void PrintLeakCounts(string phase, in LeakCounts counts) =>
        GD.Print(
            $"[LeakCut] {phase}: ObjectCount={counts.Objects}; " +
            $"ObjectResourceCount={counts.Resources}; ObjectNodeCount={counts.Nodes}.");

    private static void PrintLeakDelta(
        string phase,
        in LeakCounts before,
        in LeakCounts after) =>
        GD.Print(
            $"[LeakCut] {phase}: ObjectCount={before.Objects}->{after.Objects} " +
            $"(delta {after.Objects - before.Objects}); " +
            $"ObjectResourceCount={before.Resources}->{after.Resources} " +
            $"(delta {after.Resources - before.Resources}); " +
            $"ObjectNodeCount={before.Nodes}->{after.Nodes} " +
            $"(delta {after.Nodes - before.Nodes}).");

    private void TestEncounterProfiles()
    {
        EncounterProfile campaign = EncounterProfiles.CampaignMission("boss_fixed_1", EncounterProfiles.CampaignWavesPerBoss);
        EncounterProfile horde = EncounterProfiles.Horde;
        Assert(campaign.StageCount == 7 &&
               campaign.WaveCount == 20 &&
               EncounterProfiles.BossForWave(campaign, campaign.WaveCount) == "boss_fixed_1" &&
               EncounterProfiles.BossForWave(campaign, 3) == "elite_enforcer",
            "Campaign profile must preserve the seven fixed bosses and its shared wave schedule.");
        Assert(horde.WaveCount == 20 &&
               EncounterProfiles.BossForWave(horde, 10) == "elite_enforcer" &&
               EncounterProfiles.BossForWave(horde, 20) == "elite_colossus" &&
               HordeModeController.RiskRewardMultiplier == 0.3f &&
               horde.UsesSharedAi &&
               horde.UsesClosedCorridors &&
               horde.UsesStructures &&
               horde.UsesSharedLootScoring,
            "Horde profile must retain shared combat systems and its 20-wave boss schedule.");
    }

    private void TestHordeMilestone()
    {
        Assert(
            Mathf.IsEqualApprox(
                HordeLootAndScoringSystem.ScoreMultiplierPerWaveStep,
                HordeLootAndScoringSystem.CalculateWaveScoreMultiplier(
                    HordeLootAndScoringSystem.WavesPerScoreMultiplierStep)) &&
            Mathf.IsEqualApprox(
                0.81f,
                HordeLootAndScoringSystem.CalculateWaveScoreMultiplier(
                    HordeLootAndScoringSystem.WavesPerScoreMultiplierStep * 2)),
            "Horde score scaling must compound exponentially once per three-wave step.");
        Assert(
            HordeModeController.GetScheduledBossId(HordeModeController.Wave100Milestone) ==
                EncounterProfiles.HordeFinalBossId &&
            HordeModeController.GetConfiguredBaseEnemyCount(
                HordeModeController.Wave100Milestone) == 1,
            "Wave 100 must schedule only its configured Colossus milestone boss.");
        Assert(
            HordeLootAndScoringSystem.CalculateWave100ScoreBonus(0) ==
                HordeLootAndScoringSystem.Wave100RewardBonusPoints * 2 &&
            HordeLootAndScoringSystem.CalculateWave100ScoreBonus(
                HordeLootAndScoringSystem.Wave100RewardThresholdPoints) ==
                HordeLootAndScoringSystem.Wave100RewardBonusPoints * 2,
            "The configured wave-100 bonus must still award score after the threshold was reached.");
    }

    private void TestSharedPassageGeometry()
    {
        EncounterProfile campaign = EncounterProfiles.CampaignMission("boss_fixed_1", 5);
        var geometry = new Node3D { Name = "CampMapGeometry" };
        try
        {
            EncounterArenaBuilder.BuildClosedStructures(
                geometry,
                campaign,
                new BoxMesh { Size = Vector3.One },
                new StandardMaterial3D(),
                new StandardMaterial3D());

            StaticBody3D left = geometry.GetNode<StaticBody3D>(
                "VIPRescueDefenseBuilding/VIPEastEntranceLeft");
            StaticBody3D right = geometry.GetNode<StaticBody3D>(
                "VIPRescueDefenseBuilding/VIPEastEntranceRight");
            CollisionShape3D leftCollision = left.GetNode<CollisionShape3D>("CollisionShape3D");
            BoxShape3D leftShape = leftCollision.Shape as BoxShape3D
                ?? throw new InvalidOperationException("VIP passage wall has no box collision.");
            float clearWidth = Mathf.Abs(left.Position.Z - right.Position.Z) - leftShape.Size.Z;
            Assert(Mathf.IsEqualApprox(clearWidth, EncounterArenaBuilder.PassageClearWidth),
                "The shared building entrance must preserve the 4.5m clear passage.");
            Assert(geometry.GetNodeOrNull<StaticBody3D>("VIPPlazaCorridorNorth") is not null &&
                   geometry.GetNodeOrNull<StaticBody3D>("ResourceSideCorridorEast") is not null,
                "Shared campaign geometry must include the closed plaza and side corridors.");
        }
        finally
        {
            geometry.Free();
        }
    }

    private void TestBossCountdownSchedule()
    {
        const long now = 1_700_000_000;
        long target = now + WorldEventScheduler.IntervalSeconds;
        Assert(
            BossCountdownSchedule.SecondsUntilNextCallback(target, now) ==
                WorldEventScheduler.IntervalSeconds - BossCountdownSchedule.WarningSeconds &&
            BossCountdownSchedule.IsWarningDue(
                target,
                target - BossCountdownSchedule.WarningSeconds),
            "World boss scheduler must signal the five-minute warning and schedule its target.");

        CampaignDirector director = CampaignDirector.Instance
            ?? throw new InvalidOperationException("CampaignDirector autoload is unavailable.");
        var state = new WorldEventSaveData { NextEventUnixSeconds = target };
        int emitted = 0;
        void OnCountdown(string bossId, long targetUnixSeconds) => emitted++;
        EventBus.Instance.OnBossCountdownDue += OnCountdown;
        try
        {
            Assert(director.TryPublishWorldBossCountdown(state, target - 300) &&
                   director.TryPublishWorldBossCountdown(state, target - 300) &&
                   emitted == 1,
                "Active campaign director must emit the countdown once per scheduled target.");
        }
        finally
        {
            EventBus.Instance.OnBossCountdownDue -= OnCountdown;
        }
    }

    private void TestEncounterRetryReset()
    {
        Orchestrator orchestrator = Orchestrator.Instance
            ?? throw new InvalidOperationException("Orchestrator autoload is unavailable.");
        uint originalWord = orchestrator.StateWord;
        try
        {
            orchestrator.SetPresentationFlag(BooleanAtlasMasks.HpCritLatch, enabled: true);
            orchestrator.SetPresentationFlag(BooleanAtlasMasks.LastHitTrophy, enabled: true);
            orchestrator.ClearEncounterLatches();
            Assert((orchestrator.StateWord & BooleanAtlasMasks.EncounterLatchMask) == 0 &&
                   (orchestrator.StateWord & BooleanAtlasMasks.PersistentMetaMask) ==
                   BooleanAtlasMasks.PersistentMetaMask,
                "Retry reset must clear encounter latches while retaining persistent meta flags.");
        }
        finally
        {
            orchestrator.SetPresentationStateWord(
                (ushort)(originalWord >> BooleanAtlasMasks.CharacterIdShift),
                (byte)(originalWord >> BooleanAtlasMasks.SystemIdShift),
                (byte)originalWord);
        }
    }

    private async Task TestHordeEvents()
    {
        Assert(HordeModeController.GetEnemyCountForWave(1) == 50 &&
               HordeModeController.GetEnemyCountForWave(5) == 50 &&
               HordeModeController.GetEnemyCountForWave(6) == 60 &&
               HordeModeController.GetEnemyCountForWave(10) == 60 &&
               HordeModeController.GetEnemyCountForWave(11) == 80 &&
               HordeModeController.GetEnemyCountForWave(15) == 80 &&
               HordeModeController.GetEnemyCountForWave(16) == 100 &&
               HordeModeController.GetEnemyCountForWave(19) == 100 &&
               HordeModeController.GetEnemyCountForWave(20) == 30 &&
               HordeModeController.GetEnemyCountForWave(21) == 104 &&
               HordeModeController.GetEnemyCountForWave(25) == 120,
            "Horde wave counts do not match the performance-conscious schedule.");

        bool hadSavedProgress = Godot.FileAccess.FileExists("user://horde_progress.json");
        string savedProgress = ReadUserFile("user://horde_progress.json", hadSavedProgress);
        EventBus eventBus = EventBus.Instance;
        int startedWave = 0;
        int progressWave = 0;
        int bossWave = 0;
        void OnWaveStarted(int wave, int _, int __) => startedWave = wave;
        void OnWaveProgress(int wave, int _, int __, int ___) => progressWave = wave;
        void OnBossSpawned(int wave, string _) => bossWave = wave;

        eventBus.OnHordeWaveStarted += OnWaveStarted;
        eventBus.OnHordeWaveProgress += OnWaveProgress;
        eventBus.OnHordeBossSpawned += OnBossSpawned;

        HordeModeController? horde = null;
        PackedScene? hordeScene = null;
        EnemyController? pooledEnemy = null;
        long objectCountBefore = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        long resourceCountBefore = (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
        long nodeCountBefore = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        try
        {
            hordeScene = ResourceLoader.Load<PackedScene>(
                "res://Scenes/Modes/Horde/HordeCamp.tscn")
                ?? throw new InvalidOperationException("HordeCamp scene could not be loaded.");
            horde = hordeScene.Instantiate<HordeModeController>();
            AddChild(horde);

            if (HasUserArgument("--horde-teardown-before-prewarm"))
                return;

            if (HasUserArgument("--horde-teardown-after-prewarm"))
            {
                for (int frame = 0;
                     frame < 300 && horde.PooledEnemyCount < ExpectedHordePrewarmedEnemies;
                     frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }

                Assert(horde.PooledEnemyCount == ExpectedHordePrewarmedEnemies,
                    "Horde prewarm did not retain its full pool before teardown.");
                return;
            }

            for (int frame = 0; frame < 300 && horde.CurrentWave == 0; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            Assert(horde.TotalWaves == EncounterProfiles.HordeTotalWaves,
                "Horde must use the shared 20-wave encounter profile.");
            TestHordePhysicalLayout(horde);
            int performanceLimit = horde.DynamicMaximumConcurrentEnemies;
            horde.SetDynamicSpawnMultiplier(1.5f);
            horde.SetDynamicMaximumConcurrentEnemies(150);
            Assert(Mathf.IsEqualApprox(horde.DynamicSpawnMultiplier, 1.5f),
                "Horde manager did not apply the dynamic spawn multiplier.");
            Assert(horde.DynamicMaximumConcurrentEnemies == Math.Min(150, performanceLimit),
                "Horde manager did not preserve the effective performance-aware enemy limit.");
            horde.SetPerformanceEnemyLimit(10);
            Assert(horde.DynamicMaximumConcurrentEnemies == 10,
                "Horde manager exceeded the low-FPS enemy limit.");
            horde.SetPerformanceEnemyLimit(150);
            Assert(horde.DynamicMaximumConcurrentEnemies == 150,
                "Horde manager did not apply the director limit after the performance cap was raised.");

            Assert(horde.CurrentWave == 1, "Horde manager did not auto-start wave 1.");
            Assert(GetTree().GetNodesInGroup("Player").Count == 1,
                "Horde integration must instantiate exactly one PlayerController.");
            Node3D enemiesRoot = horde.GetNode<Node3D>("Enemies");
            if (enemiesRoot.GetChildCount() > 0)
                pooledEnemy = enemiesRoot.GetChild(0) as EnemyController;
            Assert(pooledEnemy is not null && pooledEnemy.PoolReturnHandler is not null,
                "Horde prewarm did not retain an enemy return handler before teardown.");
            Assert(startedWave == 1, "Horde wave-start event was not forwarded.");
            Assert(progressWave == 1, "Horde wave-progress event was not forwarded.");
            int expectedWaveCount = Mathf.Min(
                HordeModeController.MaximumWaveEnemyQuota,
                Mathf.Min(
                    3000,
                    Mathf.CeilToInt(
                        HordeModeController.GetEnemyCountForWave(1) *
                        horde.CurrentBreachDirective.SpawnPressureMultiplier *
                        horde.DynamicSpawnMultiplier)));
            Assert(horde.CurrentWaveEnemyCount == expectedWaveCount,
                "Horde wave size did not reflect the dynamic spawn multiplier.");
            Assert(bossWave == 0, "A non-leader wave emitted a boss event.");
            TestHordeEnvironmentTransitions(horde);

            horde.SetDynamicSpawnMultiplier(2.0f);
            int expectedUpdatedWaveCount = Mathf.Min(
                HordeModeController.MaximumWaveEnemyQuota,
                Mathf.Min(
                    3000,
                    Mathf.CeilToInt(
                        HordeModeController.GetEnemyCountForWave(1) *
                        horde.CurrentBreachDirective.SpawnPressureMultiplier *
                        horde.DynamicSpawnMultiplier)));
            Assert(horde.CurrentWaveEnemyCount == expectedUpdatedWaveCount,
                "Changing the dynamic multiplier did not update the active wave target.");

            horde.SetDynamicSpawnMultiplier(0.8f);
            Assert(Mathf.IsEqualApprox(horde.DynamicSpawnMultiplier, 0.8f),
                "FPS Guard could not lower the Horde spawn multiplier below one.");
        }
        finally
        {
            int pooledCountBeforeTeardown = horde?.PooledEnemyCount ?? 0;
            if (horde is not null)
                await horde.PrepareForSceneExitAsync();
            horde?.Free();
            horde = null;
            hordeScene = null;
            if (pooledEnemy is not null)
                Assert(pooledEnemy.PoolReturnHandler is null,
                    "Horde teardown retained a pooled enemy return-handler closure.");
            pooledEnemy = null;
            RestoreUserFile("user://horde_progress.json", hadSavedProgress, savedProgress);
            eventBus.OnHordeWaveStarted -= OnWaveStarted;
            eventBus.OnHordeWaveProgress -= OnWaveProgress;
            eventBus.OnHordeBossSpawned -= OnBossSpawned;
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            long objectCountAfter = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
            long resourceCountAfter = (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
            long nodeCountAfter = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
            GD.Print(
                $"[LeakAudit] Horde fixture ObjectCount={objectCountBefore}->{objectCountAfter} " +
                $"PooledBeforeTeardown={pooledCountBeforeTeardown}; " +
                $"(delta {objectCountAfter - objectCountBefore}); " +
                $"ObjectResourceCount={resourceCountBefore}->{resourceCountAfter} " +
                $"(delta {resourceCountAfter - resourceCountBefore}); " +
                $"ObjectNodeCount={nodeCountBefore}->{nodeCountAfter} " +
                $"(delta {nodeCountAfter - nodeCountBefore}).");
        }
    }

    private void TestEnvironmentRules()
    {
        var noBias = new EnvironmentBiasSnapshot(0, 0, 0, 0, 0, 0);
        EnvironmentDecision withinBlock = EnvironmentRules.Evaluate(4, true, true, true, in noBias);
        Assert(!withinBlock.IsBlockBoundary &&
               withinBlock.HasTileTarget &&
               withinBlock.HasSkyboxTarget &&
               withinBlock.HasAudioTargets &&
               !withinBlock.IsBiasThresholdMet &&
               withinBlock.SelectedBranch == EnvironmentBranch.C &&
               withinBlock.AppliedRule == EnvironmentRule.HoldWithinWaveBlock,
            "The five deterministic decision flags or within-block rule were incorrect.");

        var exactThreshold = new EnvironmentBiasSnapshot(3, 2, 0, 0, 0, 0);
        EnvironmentDecision branchC = EnvironmentRules.Evaluate(5, true, true, true, in exactThreshold);
        Assert(branchC.IsBlockBoundary &&
               branchC.IsBiasThresholdMet &&
               branchC.BiasShare >= EnvironmentRules.BiasThreshold &&
               branchC.SelectedBranch == EnvironmentBranch.C &&
               branchC.AppliedRule == EnvironmentRule.BiasDominance,
            "The exact 60% C bias did not qualify.");

        var biasD = new EnvironmentBiasSnapshot(0, 0, 6, 4, 0, 0);
        EnvironmentDecision branchD = EnvironmentRules.Evaluate(5, true, true, true, in biasD);
        Assert(branchD.SelectedBranch == EnvironmentBranch.D &&
               branchD.BiasShare >= EnvironmentRules.BiasThreshold,
            "The 60% D bias did not select branch D.");

        var biasF = new EnvironmentBiasSnapshot(0, 0, 0, 0, 3, 2);
        EnvironmentDecision branchF = EnvironmentRules.Evaluate(5, true, true, true, in biasF);
        Assert(branchF.SelectedBranch == EnvironmentBranch.F,
            "The 60% F bias did not select branch F.");

        var tiedBias = new EnvironmentBiasSnapshot(3, 2, 3, 2, 3, 2);
        EnvironmentDecision tie = EnvironmentRules.Evaluate(5, true, true, true, in tiedBias);
        Assert(tie.SelectedBranch == EnvironmentBranch.C,
            "Equal qualified shares did not use C > D > F tie-breaking.");
        var tiedDFBias = new EnvironmentBiasSnapshot(0, 0, 3, 2, 3, 2);
        EnvironmentDecision tieDOverF = EnvironmentRules.Evaluate(5, true, true, true, in tiedDFBias);
        Assert(tieDOverF.SelectedBranch == EnvironmentBranch.D,
            "Equal D/F shares did not use D > F tie-breaking.");

        var belowThreshold = new EnvironmentBiasSnapshot(59, 41, 0, 0, 0, 0);
        EnvironmentDecision rotationC = EnvironmentRules.Evaluate(5, true, true, true, in belowThreshold);
        EnvironmentDecision rotationD = EnvironmentRules.Evaluate(10, true, true, true, in noBias);
        EnvironmentDecision rotationF = EnvironmentRules.Evaluate(15, true, true, true, in noBias);
        Assert(!rotationC.IsBiasThresholdMet &&
               rotationC.SelectedBranch == EnvironmentBranch.C &&
               rotationD.SelectedBranch == EnvironmentBranch.D &&
               rotationF.SelectedBranch == EnvironmentBranch.F &&
               rotationC.AppliedRule == EnvironmentRule.BlockRotation,
            "Below-threshold block rotation did not follow deterministic C/D/F order.");

        EnvironmentDecision noVisuals = EnvironmentRules.Evaluate(5, false, false, true, in noBias);
        EnvironmentDecision partialVisuals = EnvironmentRules.Evaluate(5, true, false, true, in noBias);
        EnvironmentDecision noAudio = EnvironmentRules.Evaluate(5, true, true, false, in noBias);
        Assert(!noVisuals.ShouldApply &&
               noVisuals.AppliedRule == EnvironmentRule.VisualTargetsUnavailable &&
               partialVisuals.ShouldApply &&
               partialVisuals.AppliedRule == EnvironmentRule.PartialVisualFallback &&
               noAudio.SelectedBranch == EnvironmentBranch.C &&
               noAudio.AppliedRule == EnvironmentRule.AudioFallback,
            "Visual/audio fallback rules produced an unexpected decision.");
    }

    private static void TestHordeEnvironmentTransitions(HordeModeController horde)
    {
        EnvironmentBinder binder = horde.EnvironmentTransitions
            ?? throw new InvalidOperationException("Horde environment binder was not registered.");
        for (int wave = 1; wave <= 4; wave++)
        {
            EnvironmentDecision hold = binder.ProcessWaveCompleted(wave);
            Assert(!hold.IsBlockBoundary && binder.AppliedTransitionCount == 0,
                "The environment changed before completing a five-wave block.");
        }

        EnvironmentDecision fifthWave = binder.ProcessWaveCompleted(5);
        EnvironmentTransitionPreset firstPreset = binder.CurrentPreset
            ?? throw new InvalidOperationException("Wave 5 did not select an environment preset.");
        Assert(fifthWave.ShouldApply &&
               binder.AppliedTransitionCount == 1 &&
               binder.CurrentBiomeId == firstPreset.BiomeId,
            "Wave 5 did not apply exactly one environment transition.");
        Assert(binder.BoundTileMaterial?.AlbedoColor == firstPreset.GroundColor,
            "The five-wave transition did not update the cached terrain material.");
        Godot.Environment skybox = binder.BoundWorldEnvironment?.Environment
            ?? throw new InvalidOperationException("The Horde skybox environment was not bound.");
        Assert(skybox.BackgroundMode == Godot.Environment.BGMode.Color &&
               skybox.BackgroundColor == firstPreset.SkyColor &&
               skybox.FogEnabled &&
               skybox.FogLightColor == firstPreset.FogColor,
            "The five-wave transition did not update the cached skybox and fog.");
        if (binder.BoundMusicDirector is { } musicDirector)
            Assert(musicDirector.CurrentMood == firstPreset.MusicMood,
                "The five-wave transition did not update the music mood.");
        if (binder.BoundHorrorDirector is { } horrorDirector)
            Assert(horrorDirector.CurrentHorror == firstPreset.HorrorLevel,
                "The five-wave transition did not coordinate the horror level.");
        if (binder.BoundMusicSfxBinder is { } musicBinder)
            Assert(musicBinder.CurrentHorror == firstPreset.HorrorLevel,
                "The five-wave transition did not reach the music SFX binder.");

        for (int wave = 6; wave <= 9; wave++)
        {
            EnvironmentDecision hold = binder.ProcessWaveCompleted(wave);
            Assert(!hold.IsBlockBoundary && binder.AppliedTransitionCount == 1,
                "The environment changed inside the second five-wave block.");
        }
        EnvironmentDecision tenthWave = binder.ProcessWaveCompleted(10);
        Assert(tenthWave.ShouldApply && binder.AppliedTransitionCount == 2,
            "Wave 10 did not apply the second environment transition.");
    }

    private static void TestHordePhysicalLayout(HordeModeController horde)
    {
        StaticBody3D perimeterNorth = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/PerimeterNorth");
        BoxShape3D perimeterShape = GetBoxShape(perimeterNorth);
        Assert(perimeterShape.Size == new Vector3(120.0f, 4.0f, 1.5f),
            "North perimeter does not match the contained 120m Horde map.");
        Assert(GetBoxShape(horde.GetNode<StaticBody3D>(
                "CampMapGeometry/PerimeterEast")).Size == new Vector3(1.5f, 4.0f, 120.0f),
            "East perimeter collision is missing or has the wrong dimensions.");

        StaticBody3D vipLeft = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/VIPRescueDefenseBuilding/VIPEastEntranceLeft");
        StaticBody3D vipRight = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/VIPRescueDefenseBuilding/VIPEastEntranceRight");
        StaticBody3D vipLintel = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/VIPRescueDefenseBuilding/VIPEastEntranceLintel");
        float vipDoorWidth = CampBuildingDoorWidth(
            GetBoxShape(vipLeft),
            GetBoxShape(vipRight),
            alongX: false,
            wallLength: 18.0f);
        float vipDoorHeight = 5.0f - GetBoxShape(vipLintel).Size.Y;
        Assert(Mathf.IsEqualApprox(vipDoorWidth, 4.5f) &&
               Mathf.IsEqualApprox(vipDoorHeight, 4.2f),
            "VIP building entrance is not 4.5m wide with 4.2m clear height.");

        StaticBody3D resourceWestLeft = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/ResourceRiskBuilding/ResourceWestEntranceLeft");
        StaticBody3D resourceWestRight = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/ResourceRiskBuilding/ResourceWestEntranceRight");
        StaticBody3D resourceSouthLeft = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/ResourceRiskBuilding/ResourceSouthEntranceLeft");
        StaticBody3D resourceSouthRight = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/ResourceRiskBuilding/ResourceSouthEntranceRight");
        Assert(Mathf.IsEqualApprox(
                CampBuildingDoorWidth(GetBoxShape(resourceWestLeft), GetBoxShape(resourceWestRight), false, 18.0f),
                4.5f) &&
               Mathf.IsEqualApprox(
                CampBuildingDoorWidth(GetBoxShape(resourceSouthLeft), GetBoxShape(resourceSouthRight), true, 18.0f),
                4.5f),
            "Resource/risk building must retain two 4.5m exits.");

        StaticBody3D vipCorridorNorth = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/VIPPlazaCorridorNorth");
        StaticBody3D vipCorridorSouth = horde.GetNode<StaticBody3D>(
            "CampMapGeometry/VIPPlazaCorridorSouth");
        float corridorClearWidth =
            Mathf.Abs(vipCorridorNorth.Position.Z - vipCorridorSouth.Position.Z) -
            GetBoxShape(vipCorridorNorth).Size.Z;
        Assert(Mathf.IsEqualApprox(corridorClearWidth, 4.5f),
            "VIP plaza corridor clear width is not 4.5m.");
        Assert(horde.GetNodeOrNull<Node3D>("FortifiedCamp") is null,
            "A solid central structure blocks the open boss plaza.");

        PackedScene aegisScene = ResourceLoader.Load<PackedScene>("res://Scenes/Entities/Aegis.tscn")
            ?? throw new InvalidOperationException("A.E.G.I.S. scene could not be loaded.");
        Node aegis = aegisScene.Instantiate();
        try
        {
            CapsuleShape3D? aegisShape =
                aegis.GetNode<CollisionShape3D>("CollisionShape3D").Shape as CapsuleShape3D;
            Assert(aegisShape is not null &&
                   vipDoorWidth > aegisShape.Radius * 2.0f &&
                   vipDoorHeight > aegisShape.Height,
                "Building entrance clearance is insufficient for the A.E.G.I.S. collision capsule.");
        }
        finally
        {
            aegis.Free();
        }
    }

    private static float CampBuildingDoorWidth(
        BoxShape3D left,
        BoxShape3D right,
        bool alongX,
        float wallLength)
    {
        float occupiedLength = alongX
            ? left.Size.X + right.Size.X
            : left.Size.Z + right.Size.Z;
        return wallLength - occupiedLength;
    }

    private static BoxShape3D GetBoxShape(StaticBody3D body)
    {
        for (int childIndex = 0; childIndex < body.GetChildCount(); childIndex++)
        {
            if (body.GetChild(childIndex) is CollisionShape3D { Shape: BoxShape3D boxShape })
                return boxShape;
        }

        throw new InvalidOperationException($"'{body.Name}' is missing its box collision.");
    }

    private void TestPvPvEEvents()
    {
        EventBus eventBus = EventBus.Instance;
        int assignedTeam = -1;
        int assignedSlot = -1;
        int eliminatedTeams = 0;
        int winningTeam = -1;
        void OnTeamAssigned(long _, int teamIndex, int slotIndex)
        {
            assignedTeam = teamIndex;
            assignedSlot = slotIndex;
        }
        void OnTeamEliminated(int _) => eliminatedTeams++;
        void OnMatchWon(int teamIndex) => winningTeam = teamIndex;

        eventBus.OnPvPvETeamAssigned += OnTeamAssigned;
        eventBus.OnPvPvETeamEliminated += OnTeamEliminated;
        eventBus.OnPvPvEMatchWon += OnMatchWon;

        PvPvEArenaController? arena = null;
        try
        {
            PackedScene scene = ResourceLoader.Load<PackedScene>(
                "res://Scenes/Modes/PvPvE/PvPvEArena.tscn")
                ?? throw new InvalidOperationException("PvPvE arena scene could not be loaded.");
            arena = scene.Instantiate<PvPvEArenaController>();
            arena.SpawnPracticeBot = false;
            AddChild(arena);

            Assert(assignedTeam == 0 && assignedSlot == 0,
                "PvPvE host assignment was not forwarded with the expected team and slot.");
            arena.EliminateTeam(0);
            arena.EliminateTeam(1);
            arena.EliminateTeam(2);
            Assert(eliminatedTeams == 3, "PvPvE team-elimination events were not forwarded.");
            Assert(winningTeam == 3, "PvPvE match-winner event was not forwarded.");
        }
        finally
        {
            arena?.Free();
            eventBus.OnPvPvETeamAssigned -= OnTeamAssigned;
            eventBus.OnPvPvETeamEliminated -= OnTeamEliminated;
            eventBus.OnPvPvEMatchWon -= OnMatchWon;
        }
    }

    private void TestSharedGameplayActions()
    {
        var inputManager = new InputManager();
        AddChild(inputManager);
        string? command = null;
        inputManager.TacticalCommandIssued += value => command = value;

        inputManager._Input(new InputEventAction { Action = "attack", Pressed = true });
        Assert(command == "Atacar", "Attack did not use the shared attack action.");
        inputManager._Input(new InputEventAction { Action = "parry", Pressed = true });
        Assert(command == "Defensa", "Defense did not use the shared parry action.");
        inputManager._Input(new InputEventAction { Action = "medkit", Pressed = true });
        Assert(command == "Curar", "Healing did not use the shared medkit action.");
        inputManager._Input(new InputEventAction { Action = "interact", Pressed = true });
        Assert(command == "Items", "Items did not use the shared interaction action.");

        Assert(HasLeftMouseBinding("fire") && HasLeftMouseBinding("attack"),
            "The firing and attack actions must share the left mouse button.");
        var physicalLeftClick = new InputEventMouseButton
        {
            ButtonIndex = MouseButton.Left,
            Pressed = true
        };
        Assert(InputMap.EventIsAction(physicalLeftClick, "fire"),
            "A physical left-click event does not resolve to the fire action.");
        Assert(InputMap.EventIsAction(physicalLeftClick, "attack"),
            "A physical left-click event does not resolve to the attack action.");
        inputManager.Free();
    }

    private void TestPvPvEFallElimination()
    {
        PvPvEArenaController arena = GD.Load<PackedScene>(
                "res://Scenes/Modes/PvPvE/PvPvEArena.tscn")
            .Instantiate<PvPvEArenaController>();
        arena.SpawnPracticeBot = true;

        try
        {
            AddChild(arena);
            PlayerController player = arena.GetNode<PlayerController>("Player");
            Assert(!player.IsDead, "The practice player was dead before falling.");
            arena._PhysicsProcess(0.0);
            Assert(arena.AliveTeamCount == PvPvEArenaController.TeamCount,
                "The practice player was eliminated while still inside the arena.");

            player.GlobalPosition = new Vector3(0.0f, -30.0f, 12.0f);
            arena._PhysicsProcess(0.0);
            Assert(player.IsDead && player.Health == 0.0f,
                "Falling below the PvPvE arena did not lethally damage the practice player.");
            Assert(arena.AliveTeamCount == PvPvEArenaController.TeamCount - 1,
                "The practice player's fall did not eliminate team 0.");
        }
        finally
        {
            arena.Free();
        }
    }

    private void TestTerrainVisualRadius()
    {
        var floorBody = new StaticBody3D { Name = "TerrainVisibilityTestFloor" };
        var floorSource = new MeshInstance3D
        {
            Name = "TerrainVisibilitySource",
            Mesh = new PlaneMesh { Size = new Vector2(50.0f, 50.0f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.2f, 0.3f, 0.4f),
                Roughness = 1.0f
            }
        };
        var floorCollision = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(50.0f, 1.0f, 50.0f) }
        };
        Shape3D sourceCollisionShape = floorCollision.Shape
            ?? throw new InvalidOperationException("The source floor collision shape was not created.");
        floorBody.AddChild(floorSource);
        floorBody.AddChild(floorCollision);
        AddChild(floorBody);

        var player = new Node3D { Position = new Vector3(7.0f, 2.0f, -4.0f) };
        AddChild(player);
        var destructibleVisual = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = Vector3.One },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.Red }
        };
        AddChild(destructibleVisual);

        Mesh sourceMesh = floorSource.Mesh
            ?? throw new InvalidOperationException("The source terrain mesh was not created.");
        PlayerCenteredTerrainVisual visual =
            PlayerCenteredTerrainVisual.Attach(this, player, floorSource);
        visual._Process(0.0);

        Assert(floorSource.Visible, "The source terrain mesh was hidden.");
        Assert(ReferenceEquals(floorSource.Mesh, sourceMesh),
            "The terrain source geometry was replaced instead of clipped.");
        Assert(!floorCollision.Disabled &&
               ReferenceEquals(floorCollision.Shape, sourceCollisionShape),
            "Terrain visibility changed or removed the floor collision.");
        Assert(destructibleVisual.Visible, "A separate destructible visual was hidden.");
        Assert(Mathf.IsEqualApprox(visual.GlobalPosition.X, player.GlobalPosition.X) &&
               Mathf.IsEqualApprox(visual.GlobalPosition.Z, player.GlobalPosition.Z),
            "The clipped floor visual did not follow the player's horizontal center.");

        ShaderMaterial terrainMaterial = floorSource.MaterialOverride as ShaderMaterial
            ?? throw new InvalidOperationException("The terrain radius shader was not applied.");
        string shaderCode = terrainMaterial.Shader?.Code
            ?? throw new InvalidOperationException("The terrain radius shader has no code.");
        Assert(shaderCode.Contains("distance(terrain_world_xz, terrain_center)") &&
               shaderCode.Contains("discard"),
            "The terrain shader does not discard fragments outside the player-centered radius.");
        Assert(Mathf.IsEqualApprox(
                terrainMaterial.GetShaderParameter("maximum_visibility_radius").AsSingle(),
                PlayerCenteredTerrainVisual.MaximumVisibilityRadius),
            "The terrain shader uses an unexpected visibility radius.");
        Vector2 initialCenter =
            terrainMaterial.GetShaderParameter("terrain_center").AsVector2();
        Assert(Mathf.IsEqualApprox(initialCenter.X, player.GlobalPosition.X) &&
               Mathf.IsEqualApprox(initialCenter.Y, player.GlobalPosition.Z),
            "The terrain shader was not initialized at the player's horizontal center.");

        player.Position = new Vector3(12.0f, 2.0f, 9.0f);
        visual._Process(0.0);
        Vector2 updatedCenter =
            terrainMaterial.GetShaderParameter("terrain_center").AsVector2();
        Assert(Mathf.IsEqualApprox(updatedCenter.X, player.GlobalPosition.X) &&
               Mathf.IsEqualApprox(updatedCenter.Y, player.GlobalPosition.Z),
            "The terrain shader did not follow the player's horizontal movement.");

        visual.Free();
        player.Free();
        floorBody.Free();
        destructibleVisual.Free();
    }

    private static bool HasLeftMouseBinding(string action)
    {
        foreach (InputEvent inputEvent in InputMap.ActionGetEvents(action))
        {
            if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left })
                return true;
        }

        return false;
    }

    private void RunTest(string name, Action test)
    {
        if (!ShouldRunTest(name))
            return;

        _tests++;
        long objectsBefore = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        long resourcesBefore = (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
        long nodesBefore = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        try
        {
            test();
            GD.Print($"[PASS] {name}");
        }
        catch (Exception exception)
        {
            _failures++;
            GD.PushError($"[FAIL] {name}: {exception}");
        }
        finally
        {
            PrintLeakAudit(name, objectsBefore, resourcesBefore, nodesBefore);
        }
    }

    private async Task RunTestAsync(string name, Func<Task> test)
    {
        if (!ShouldRunTest(name))
            return;

        _tests++;
        long objectsBefore = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        long resourcesBefore = (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
        long nodesBefore = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        try
        {
            await test();
            GD.Print($"[PASS] {name}");
        }
        catch (Exception exception)
        {
            _failures++;
            GD.PushError($"[FAIL] {name}: {exception}");
        }
        finally
        {
            PrintLeakAudit(name, objectsBefore, resourcesBefore, nodesBefore);
        }
    }

    private static void PrintLeakAudit(
        string name,
        long objectsBefore,
        long resourcesBefore,
        long nodesBefore)
    {
        long objectsAfter = (long)Performance.GetMonitor(Performance.Monitor.ObjectCount);
        long resourcesAfter = (long)Performance.GetMonitor(Performance.Monitor.ObjectResourceCount);
        long nodesAfter = (long)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount);
        GD.Print(
            $"[LeakAudit] {name}: ObjectCount={objectsBefore}->{objectsAfter} " +
            $"(delta {objectsAfter - objectsBefore}); ObjectResourceCount={resourcesBefore}->{resourcesAfter} " +
            $"(delta {resourcesAfter - resourcesBefore}); ObjectNodeCount={nodesBefore}->{nodesAfter} " +
            $"(delta {nodesAfter - nodesBefore}).");
    }

    private bool ShouldRunTest(string name) =>
        string.IsNullOrEmpty(_testFilter) ||
        string.Equals(name, _testFilter, StringComparison.Ordinal);

    private static bool HasUserArgument(string argument)
    {
        foreach (string userArgument in OS.GetCmdlineUserArgs())
        {
            if (string.Equals(userArgument, argument, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static string ReadUserFile(string path, bool exists)
    {
        if (!exists)
        {
            return string.Empty;
        }

        using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read)
            ?? throw new InvalidOperationException($"Could not read {path}: {Godot.FileAccess.GetOpenError()}.");
        return file.GetAsText();
    }

    private static void RestoreUserFile(string path, bool existed, string originalContents)
    {
        if (existed)
        {
            using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write)
                ?? throw new InvalidOperationException(
                    $"Could not restore {path}: {Godot.FileAccess.GetOpenError()}.");
            file.StoreString(originalContents);
            return;
        }

        if (Godot.FileAccess.FileExists(path))
        {
            Error error = DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
            if (error != Error.Ok)
            {
                throw new InvalidOperationException($"Could not remove test-created {path}: {error}.");
            }
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
