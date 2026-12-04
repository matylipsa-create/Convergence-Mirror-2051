using System;
using Convergence.Binders;
using Godot;
using Sinerys.Vision.Modes.Horde;

namespace ConquerOfDarkness.Tests;

public partial class AluvionTestRunner : Node
{
    public override void _Ready()
    {
        try
        {
            TestBooleanRulesAndPerformanceBoundaries();
            TestBiasThresholdAndBranches();
            TestDeterministicTieBreak();
            TestHordeRhythmAndEffectiveLimits();
            TestSafeHordeBinding();
            GD.Print("ALUVION_TEST_RESULT=PASS");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"ALUVION_TEST_RESULT=FAIL {exception.Message}");
            GetTree().Quit(1);
        }
    }

    private static void TestBooleanRulesAndPerformanceBoundaries()
    {
        AluvionDecision lowFps = Evaluate(44, 0.2f, 0.2f, default);
        Assert(lowFps.IsLowFpsWaveThrottleRequired, "44 FPS must enable wave throttling.");
        Assert(!lowFps.IsHighTensionEscalationRequired, "Low tension must not trigger escalation.");
        Assert(!lowFps.IsClaustrophobiaEscalationRequired, "Low claustrophobia must not trigger escalation.");
        Assert(!lowFps.IsBiasThresholdMet, "Empty bias samples must not qualify.");
        Assert(!lowFps.IsBiasTieBreakRequired, "Empty bias samples must not request a tie-break.");
        Assert(lowFps.SelectedBranch == AluvionBranch.C, "Low FPS must select branch C.");
        Assert(lowFps.AppliedRule == AluvionRule.LowFpsWaveThrottle, "Low FPS must report its rule.");
        Assert(
            Math.Abs(lowFps.TargetSpawnMultiplier - AluvionRules.LowFpsSpawnMultiplier) < 0.0001f,
            "Low FPS must apply the deterministic spawn throttle.");
        Assert(
            Math.Min(lowFps.DirectorEnemyLimit, ArtbinderRules.GetActiveEnemyLimit(44)) == 10,
            "The combined Horde and Artbinder caps must preserve the 10-enemy limit below 45 FPS.");

        AluvionDecision atThreshold = Evaluate(45, 0.2f, 0.2f, default);
        Assert(!atThreshold.IsLowFpsWaveThrottleRequired, "Exactly 45 FPS must not throttle.");
        Assert(ArtbinderRules.GetActiveEnemyLimit(45) == 14, "The normal performance cap must remain 14 at 45 FPS.");

        AluvionDecision highTension = Evaluate(60, 0.7f, 0.0f, default);
        Assert(highTension.IsHighTensionEscalationRequired, "Tension at 0.7 must trigger escalation.");
        Assert(highTension.SelectedBranch == AluvionBranch.D, "High tension must select branch D.");
        Assert(highTension.AppliedRule == AluvionRule.HighTensionEscalation, "High tension must report its rule.");
        Assert(
            highTension.TargetSpawnMultiplier == HordeModeController.MaximumDynamicSpawnMultiplier,
            "High tension must target the Horde's configured maximum spawn rate.");

        AluvionDecision claustrophobic = Evaluate(60, 0.2f, 0.81f, default);
        Assert(
            claustrophobic.IsClaustrophobiaEscalationRequired,
            "Claustrophobia above 0.8 must trigger its rule.");
        Assert(claustrophobic.SelectedBranch == AluvionBranch.C, "Claustrophobia must select branch C.");
        Assert(
            claustrophobic.AppliedRule == AluvionRule.ClaustrophobiaEscalation,
            "Claustrophobia must report its rule.");
    }

    private static void TestBiasThresholdAndBranches()
    {
        AluvionDecision cBranch = Evaluate(
            60,
            0.2f,
            0.2f,
            new AluvionBiasSnapshot(3, 2, 0, 0, 0, 0));
        Assert(cBranch.IsBiasThresholdMet, "A/(A+B) exactly 60% must qualify.");
        Assert(!cBranch.IsBiasTieBreakRequired, "A single qualifying branch must not request a tie-break.");
        Assert(cBranch.SelectedBranch == AluvionBranch.C, "A dominant C bias must select branch C.");
        Assert(cBranch.AppliedRule == AluvionRule.VisualBiasDominance, "A single bias must report the bias rule.");

        AluvionDecision fBranch = Evaluate(
            60,
            0.2f,
            0.2f,
            new AluvionBiasSnapshot(0, 0, 0, 0, 3, 2));
        Assert(fBranch.IsBiasThresholdMet, "A dominant F sample must meet the same threshold.");
        Assert(fBranch.SelectedBranch == AluvionBranch.F, "A dominant F bias must select branch F.");
        Assert(
            Math.Abs(fBranch.TargetSpawnMultiplier - AluvionRules.FeintSpawnMultiplier) < 0.0001f,
            "Branch F must apply its deterministic feint pacing.");
    }

    private static void TestDeterministicTieBreak()
    {
        AluvionDecision cWins = Evaluate(
            60,
            0.2f,
            0.2f,
            new AluvionBiasSnapshot(
                BranchCA: 3, BranchCB: 2,
                BranchDA: 6, BranchDB: 4,
                BranchFA: 9, BranchFB: 6));
        Assert(cWins.IsBiasTieBreakRequired, "Multiple qualified branches must request a tie-break.");
        Assert(cWins.AppliedRule == AluvionRule.BiasMarginTieBreak, "The tie-break rule must be reported.");
        Assert(cWins.SelectedBranch == AluvionBranch.C, "Equal margins must prefer C over D and F.");
        Assert(cWins.BiasWinner == AluvionBranch.C, "The winning bias must report branch C.");

        AluvionDecision dWins = Evaluate(
            60,
            0.2f,
            0.2f,
            new AluvionBiasSnapshot(
                BranchCA: 1, BranchCB: 2,
                BranchDA: 3, BranchDB: 2,
                BranchFA: 6, BranchFB: 4));
        Assert(dWins.SelectedBranch == AluvionBranch.D, "Equal D/F margins must prefer D.");
    }

    private static void TestHordeRhythmAndEffectiveLimits()
    {
        AluvionDecision calm = Evaluate(60, 0.0f, 0.0f, default);
        Assert(calm.DirectorEnemyLimit == AluvionRules.MinimumConcurrentEnemies,
            "Zero pressure must use the minimum director demand.");

        AluvionDecision maximumPressure = Evaluate(60, 1.0f, 0.0f, default);
        Assert(
            maximumPressure.DirectorEnemyLimit == HordeModeController.MaximumConcurrentEnemies,
            "Maximum tension must stay within Horde's hard concurrent-enemy limit.");

        AluvionDecision tensionAndFps = Evaluate(44, 1.0f, 1.0f, default);
        Assert(tensionAndFps.SelectedBranch == AluvionBranch.C,
            "The low-FPS rule must take priority over tension escalation.");
        Assert(
            tensionAndFps.TargetSpawnMultiplier == AluvionRules.LowFpsSpawnMultiplier,
            "Low FPS must prevent tension from overriding the spawn throttle.");
    }

    private static void TestSafeHordeBinding()
    {
        var firstController = new HordeModeController();
        var secondController = new HordeModeController();
        var agent = new AluvionDirectorAgent();
        try
        {
            agent.BindHordeController(firstController);
            agent.BindHordeController(firstController);
            Assert(
                ReferenceEquals(agent.BoundHordeController, firstController),
                "Binding the same Horde controller must be safe and idempotent.");
            AssertThrows<InvalidOperationException>(
                () => agent.BindHordeController(secondController),
                "Binding a different Horde controller must be rejected.");
        }
        finally
        {
            agent.Free();
            firstController.Free();
            secondController.Free();
        }
    }

    private static AluvionDecision Evaluate(
        int fps,
        float tension,
        float claustrophobia,
        in AluvionBiasSnapshot bias) =>
        AluvionRules.Evaluate(fps, tension, claustrophobia, bias);

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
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
