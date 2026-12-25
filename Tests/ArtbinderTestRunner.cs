using System;
using Convergence.Binders;
using Godot;

namespace ConquerOfDarkness.Tests;

public partial class ArtbinderTestRunner : Node
{
    public override void _Ready()
    {
        try
        {
            TestBooleanStateAndPerformanceBoundary();
            TestVfxPoolPressureRule();
            TestBossSpriteBudgetRule();
            TestTensionAndStyleRules();
            TestBiasThresholdAndTieBreak();
            GD.Print("ARTBINDER_TEST_RESULT=PASS");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"ARTBINDER_TEST_RESULT=FAIL {exception.Message}");
            GetTree().Quit(1);
        }
    }

    private static void TestBooleanStateAndPerformanceBoundary()
    {
        ArtbinderDecision belowThreshold = Evaluate(
            fps: 44,
            isBoss: false,
            spriteBudgetAvailable: true,
            activeVfxCount: 0,
            tension: 0.2f,
            isLinearCelStyleEnforced: true,
            bias: default);
        Assert(belowThreshold.IsLowFpsVisualThrottleRequired, "44 FPS must require visual throttling.");
        Assert(belowThreshold.ActiveEnemyLimit == 10, "FPS below 45 must cap active enemies at 10.");
        Assert(belowThreshold.SelectedBranch == ArtbinderBranch.C, "Low FPS must select branch C.");
        Assert(belowThreshold.AppliedRule == ArtbinderRule.PerformanceContention, "Low FPS must report the contention rule.");
        Assert(!belowThreshold.IsBossSprite128BudgetAllowed, "Low FPS must deny new boss sprites.");
        Assert(!belowThreshold.IsVisualBiasDominant, "Empty bias samples must not be dominant.");
        Assert(belowThreshold.IsLinearCelStyleEnforced, "The cel style flag must reflect its input.");
        Assert(!belowThreshold.IsVfxPoolPressureHigh, "An empty VFX pool must not be under pressure.");
        Assert(belowThreshold.IsBossTextureBudgetAvailable, "A free boss texture budget must be reported.");
        Assert(
            HardwareCapabilityDetector.GetLowFpsThresholdForProfile(PerformanceProfile.Boost60) == 45.0f,
            "The Boost60 profile must use the exact 45 FPS throttle threshold.");
        var invalidThresholdAgent = new ArtbinderSynapseAgent();
        try
        {
            AssertThrows<ArgumentOutOfRangeException>(
                () => invalidThresholdAgent.SetLowFpsThreshold(60.0f),
                "The Artbinder threshold must not diverge from the fixed 45 FPS rule.");
        }
        finally
        {
            invalidThresholdAgent.Free();
        }

        ArtbinderDecision atThreshold = Evaluate(
            45, false, true, 0, 0.2f, true, default);
        Assert(!atThreshold.IsLowFpsVisualThrottleRequired, "Exactly 45 FPS must not trigger the <45 rule.");
        Assert(atThreshold.ActiveEnemyLimit == 14, "At 45 FPS the normal 14-enemy cap must apply.");
    }

    private static void TestVfxPoolPressureRule()
    {
        ArtbinderDecision belowPressure = Evaluate(
            60,
            false,
            true,
            ArtbinderRules.VfxPoolPressureThreshold - 1,
            0.2f,
            true,
            default);
        Assert(!belowPressure.IsVfxPoolPressureHigh, "Pressure must remain false below 24 of 32 effects.");

        ArtbinderDecision atPressure = Evaluate(
            60,
            false,
            true,
            ArtbinderRules.VfxPoolPressureThreshold,
            0.2f,
            true,
            default);
        Assert(atPressure.IsVfxPoolPressureHigh, "24 active effects must trigger VFX pressure.");
        Assert(atPressure.SelectedBranch == ArtbinderBranch.C, "VFX pressure must select branch C.");
        Assert(atPressure.ActiveEnemyLimit == 14, "VFX pressure alone must not apply the low-FPS enemy cap.");
    }

    private static void TestBossSpriteBudgetRule()
    {
        long spriteBytes = ArtbinderRules.EstimatedBossSpriteBytes;
        long boost60Budget = ArtbinderRules.GetBossTextureBudget(PerformanceProfile.Boost60);
        Assert(boost60Budget == spriteBytes, "Boost60 may reserve at most one boss sprite.");
        Assert(
            ArtbinderRules.IsBossTextureReservationAllowed(
                true, false, 128, 128, 4, 0, boost60Budget),
            "A boss may reserve one 128x128 RGBA sprite on Boost60.");
        Assert(
            !ArtbinderRules.IsBossTextureReservationAllowed(
                true, false, 128, 128, 4, spriteBytes, boost60Budget),
            "A second sprite must exceed the Boost60 reservation.");
        Assert(
            !ArtbinderRules.IsBossTextureReservationAllowed(
                false, false, 128, 128, 4, 0, ArtbinderRules.MaximumBossTextureBudgetBytes),
            "Non-boss entities must not reserve boss sprites.");
        Assert(
            !ArtbinderRules.IsBossTextureReservationAllowed(
                true, true, 128, 128, 4, 0, boost60Budget),
            "Low FPS must deny a boss sprite.");
        Assert(
            !ArtbinderRules.IsBossTextureReservationAllowed(
                true, false, 127, 128, 4, 0, boost60Budget),
            "Boss sprite dimensions must be exactly 128x128.");

        ArtbinderDecision boss = Evaluate(
            60, true, true, 0, 0.2f, true, default);
        Assert(boss.IsBossSprite128BudgetAllowed, "A reserved budget must set the boss sprite boolean.");
        Assert(boss.SelectedBranch == ArtbinderBranch.D, "An eligible boss sprite must select branch D.");
        Assert(boss.AppliedRule == ArtbinderRule.BossSpriteBudget, "Boss detail must report its rule.");
    }

    private static void TestTensionAndStyleRules()
    {
        ArtbinderDecision tension = Evaluate(
            60, false, true, 0, 0.7f, true, default);
        Assert(tension.SelectedBranch == ArtbinderBranch.F, "High tension must select visual response branch F.");
        Assert(tension.AppliedRule == ArtbinderRule.TensionVisualResponse, "High tension must report its rule.");

        ArtbinderDecision styleFallback = Evaluate(
            60, false, true, 0, 0.2f, false, default);
        Assert(!styleFallback.IsLinearCelStyleEnforced, "The style boolean must report failed enforcement.");
        Assert(styleFallback.SelectedBranch == ArtbinderBranch.F, "A non-cel style must select fallback branch F.");
        Assert(styleFallback.AppliedRule == ArtbinderRule.CelStyleEnforcement, "Style fallback must report its rule.");
    }

    private static void TestBiasThresholdAndTieBreak()
    {
        ArtbinderDecision tied = Evaluate(
            60,
            false,
            true,
            0,
            0.2f,
            true,
            new ArtbinderBiasSnapshot(
                BranchCA: 3, BranchCB: 2,
                BranchDA: 6, BranchDB: 4,
                BranchFA: 9, BranchFB: 6));
        Assert(tied.IsVisualBiasDominant, "A/(A+B) exactly 60% must qualify.");
        Assert(tied.SelectedBranch == ArtbinderBranch.C, "Equal margins must deterministically prefer C over D and F.");
        Assert(tied.BiasWinner == ArtbinderBranch.C, "The C>D>F tie-break must report C as winner.");
        Assert(Math.Abs(tied.BiasMargin) < 0.000001, "An exact 60% share must have zero margin.");

        ArtbinderDecision dTie = Evaluate(
            60,
            false,
            true,
            0,
            0.2f,
            true,
            new ArtbinderBiasSnapshot(
                BranchCA: 1, BranchCB: 2,
                BranchDA: 3, BranchDB: 2,
                BranchFA: 6, BranchFB: 4));
        Assert(dTie.SelectedBranch == ArtbinderBranch.D, "Equal D/F margins must prefer D.");

        ArtbinderDecision fBias = Evaluate(
            60,
            false,
            true,
            0,
            0.2f,
            true,
            new ArtbinderBiasSnapshot(
                BranchCA: 0, BranchCB: 1,
                BranchDA: 0, BranchDB: 1,
                BranchFA: 3, BranchFB: 2));
        Assert(fBias.SelectedBranch == ArtbinderBranch.F, "A qualified F bias must select branch F.");
    }

    private static ArtbinderDecision Evaluate(
        int fps,
        bool isBoss,
        bool spriteBudgetAvailable,
        int activeVfxCount,
        float tension,
        bool isLinearCelStyleEnforced,
        in ArtbinderBiasSnapshot bias) =>
        ArtbinderRules.Evaluate(
            fps,
            isBoss,
            spriteBudgetAvailable,
            activeVfxCount,
            tension,
            isLinearCelStyleEnforced,
            bias);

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
