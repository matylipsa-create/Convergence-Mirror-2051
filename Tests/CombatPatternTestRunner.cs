using ConquerOfDarkness;
using Convergence.Binders;
using Godot;

namespace Sinerys.Tests;

public partial class CombatPatternTestRunner : Node
{
    private int _failures;
    private int _cases;

    public override void _Ready()
    {
        TestNoTriggers();
        TestPerfectParryThreshold();
        TestFocusDominanceAndBranchC();
        TestMultiplayerAoeThresholdAndTieBreak();
        TestPatternReadBranchF();
        TestBiasMarginTieBreak();
        TestAutomaticBiasSamples();
        TestBranchDPosture();
        TestFeintStateAndSignal();

        GD.Print($"Combat pattern tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases={_cases - _failures}/{_cases}.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestNoTriggers()
    {
        CombatPatternDecision decision = CombatPatternRules.Evaluate(Snapshot());
        Assert(!decision.IsPerfectParryStreak300, "The parry threshold should be false below 300.");
        Assert(!decision.IsHeadOrPartFocusDominant, "Focus should be false without hits.");
        Assert(!decision.IsMultiPlayerAoeRequired, "AOE should be false below four players.");
        Assert(!decision.IsPatternReadDetected, "Pattern read should be false without repetition.");
        Assert(!decision.IsBiasThresholdMet, "Bias should be false without A/B samples.");
        Assert(decision.SelectedBranch == CombatPatternBranch.None, "No triggers should select no branch.");
    }

    private void TestPerfectParryThreshold()
    {
        CombatPatternDecision below = CombatPatternRules.Evaluate(Snapshot(perfectParryStreak: 299));
        Assert(!below.IsPerfectParryStreak300, "299 perfect parries must not trigger branch D.");

        CombatPatternDecision atThreshold = CombatPatternRules.Evaluate(
            Snapshot(perfectParryStreak: 300));
        Assert(atThreshold.IsPerfectParryStreak300, "300 perfect parries must trigger.");
        Assert(atThreshold.SelectedBranch == CombatPatternBranch.D, "The parry rule must select branch D.");
        Assert(atThreshold.Rule == CombatPatternRule.PerfectParryStreak300, "The parry rule must be reported.");
    }

    private void TestFocusDominanceAndBranchC()
    {
        CombatPatternDecision below = CombatPatternRules.Evaluate(
            Snapshot(headOrPartHits: 2, totalPlayerHits: 5, branchCA: 3, branchCB: 2));
        Assert(!below.IsHeadOrPartFocusDominant, "Two of five focus hits are below 60 percent.");

        CombatPatternDecision atThreshold = CombatPatternRules.Evaluate(
            Snapshot(headOrPartHits: 3, totalPlayerHits: 5, branchCA: 3, branchCB: 2));
        Assert(atThreshold.IsHeadOrPartFocusDominant, "Three of five focus hits meet 60 percent.");
        Assert(atThreshold.IsBiasThresholdMet, "Three A samples and two B samples meet 60 percent.");
        Assert(atThreshold.SelectedBranch == CombatPatternBranch.C, "Dominant focus plus bias must select C.");
    }

    private void TestMultiplayerAoeThresholdAndTieBreak()
    {
        CombatPatternDecision threePlayers = CombatPatternRules.Evaluate(Snapshot(playerCount: 3));
        Assert(!threePlayers.IsMultiPlayerAoeRequired, "Three players must not trigger the AOE threshold.");

        CombatPatternDecision fourPlayers = CombatPatternRules.Evaluate(Snapshot(playerCount: 4));
        Assert(fourPlayers.IsMultiPlayerAoeRequired, "Four players must trigger the AOE threshold.");
        Assert(fourPlayers.SelectedBranch == CombatPatternBranch.C, "AOE without a qualified bias defaults to C.");

        CombatPatternDecision preferD = CombatPatternRules.Evaluate(
            Snapshot(playerCount: 4, branchCA: 3, branchCB: 2, branchDA: 4, branchDB: 1));
        Assert(preferD.SelectedBranch == CombatPatternBranch.D, "AOE must choose the larger qualified margin.");
    }

    private void TestPatternReadBranchF()
    {
        CombatPatternDecision decision = CombatPatternRules.Evaluate(
            Snapshot(patternReadDetected: true));
        Assert(decision.IsPatternReadDetected, "Repeated action input must be reported.");
        Assert(decision.SelectedBranch == CombatPatternBranch.F, "Pattern read must select branch F.");
        Assert(decision.Rule == CombatPatternRule.PatternRead, "The pattern-read rule must be reported.");
    }

    private void TestBiasMarginTieBreak()
    {
        CombatPatternDecision winner = CombatPatternRules.Evaluate(
            Snapshot(branchCA: 3, branchCB: 2, branchDA: 7, branchDB: 3, branchFA: 4, branchFB: 1));
        Assert(winner.IsBiasThresholdMet, "A qualifying branch bias must be detected.");
        Assert(winner.BiasWinner == CombatPatternBranch.F, "The highest A-share margin must win.");
        Assert(winner.SelectedBranch == CombatPatternBranch.F, "The bias-only rule must select its winner.");
        Assert(winner.Rule == CombatPatternRule.BiasMarginTieBreak, "The tie-break rule must be reported.");

        CombatPatternDecision tie = CombatPatternRules.Evaluate(
            Snapshot(branchCA: 4, branchCB: 1, branchDA: 4, branchDB: 1));
        Assert(tie.BiasWinner == CombatPatternBranch.C, "Equal margins must resolve deterministically to C.");
    }

    private void TestAutomaticBiasSamples()
    {
        var focusBinder = new CombatPatternBinder();
        var focusPlayer = new PlayerController();
        Node head = new() { Name = "Head" };
        Node brokenPart = new() { Name = "BrokenPart" };
        Node metadataPart = new() { Name = "Arm" };
        metadataPart.SetMeta("IsBrokenPart", true);
        Node torsoA = new() { Name = "TorsoA" };
        Node torsoB = new() { Name = "TorsoB" };

        focusBinder.RecordPlayerHit(focusPlayer, head);
        focusBinder.RecordPlayerHit(focusPlayer, brokenPart);
        focusBinder.RecordPlayerHit(focusPlayer, metadataPart);
        focusBinder.RecordPlayerHit(focusPlayer, torsoA);
        focusBinder.RecordPlayerHit(focusPlayer, torsoB);
        CombatPatternDecision focusDecision = focusBinder.CurrentDecision;
        Assert(focusDecision.IsHeadOrPartFocusDominant, "Head and broken-part hits must classify as focus A.");
        Assert(focusDecision.IsBiasThresholdMet, "Three focus hits in five total must meet 60 percent.");
        Assert(focusDecision.BiasA == 3 && focusDecision.BiasB == 2,
            "Focus and body hits must produce deterministic C-branch A/B samples.");
        Assert(focusDecision.SelectedBranch == CombatPatternBranch.C,
            "Automatic focus samples must select branch C at 60 percent.");

        var parryBinder = new CombatPatternBinder();
        var parryPlayer = new PlayerController();
        for (int index = 0; index < 3; index++)
            parryBinder.RecordPerfectParry(parryPlayer);
        for (int index = 0; index < 2; index++)
            parryBinder.RecordFailedParry(parryPlayer);
        CombatPatternDecision parryDecision = parryBinder.CurrentDecision;
        Assert(parryDecision.BiasWinner == CombatPatternBranch.D,
            "Successful and failed parry attempts must produce D-branch samples.");
        Assert(parryDecision.BiasA == 3 && parryDecision.BiasB == 2,
            "Three successful parries and two misses must meet the exact 60-percent boundary.");
        Assert(parryDecision.SelectedBranch == CombatPatternBranch.D,
            "The parry A/B producer must select branch D at its threshold.");

        var patternBinder = new CombatPatternBinder();
        var patternPlayer = new PlayerController();
        CombatPatternAction[] repeatedWindow =
        {
            CombatPatternAction.Fire,
            CombatPatternAction.Melee,
            CombatPatternAction.Parry,
            CombatPatternAction.Fire,
            CombatPatternAction.Melee,
            CombatPatternAction.Parry
        };
        CombatPatternAction[] variedWindow =
        {
            CombatPatternAction.Fire,
            CombatPatternAction.Melee,
            CombatPatternAction.Parry,
            CombatPatternAction.Harpoon,
            CombatPatternAction.LockOn,
            CombatPatternAction.Parry
        };
        for (int index = 0; index < 3; index++)
            RecordActionWindow(patternBinder, patternPlayer, repeatedWindow);
        for (int index = 0; index < 2; index++)
            RecordActionWindow(patternBinder, patternPlayer, variedWindow);
        CombatPatternDecision patternDecision = patternBinder.CurrentDecision;
        Assert(patternDecision.IsPatternReadDetected, "A repeated six-action window must set the pattern-read flag.");
        Assert(patternDecision.BiasWinner == CombatPatternBranch.F,
            "Repeated and varied action windows must produce F-branch A/B samples.");
        Assert(patternDecision.BiasA == 3 && patternDecision.BiasB == 2,
            "Three repeated windows and two varied windows must meet the exact 60-percent boundary.");
        Assert(patternDecision.SelectedBranch == CombatPatternBranch.F,
            "Automatic pattern samples must select branch F.");

        focusBinder.Free();
        focusPlayer.Free();
        head.Free();
        brokenPart.Free();
        metadataPart.Free();
        torsoA.Free();
        torsoB.Free();
        parryBinder.Free();
        parryPlayer.Free();
        patternBinder.Free();
        patternPlayer.Free();
    }

    private void TestBranchDPosture()
    {
        Assert(
            EnemyController.ResolveCombatPosture(CombatPatternBranch.D) ==
                EnemyCombatPosture.Quadruped,
            "Branch D must resolve to the quadruped posture.");
        Assert(
            EnemyController.ResolveCombatPosture(CombatPatternBranch.C) ==
                EnemyCombatPosture.Upright &&
            EnemyController.ResolveCombatPosture(CombatPatternBranch.F) ==
                EnemyCombatPosture.Upright,
            "Branches C and F must restore the upright posture.");
    }

    private void TestFeintStateAndSignal()
    {
        var enemy = new EnemyController();
        var target = new Node3D();
        int feintSignals = 0;
        enemy.AttackFeinted += _ => feintSignals++;
        enemy.ApplyCombatPatternDecision(
            CombatPatternRules.Evaluate(Snapshot(patternReadDetected: true)));

        Assert(enemy.TryStartPatternFeint(target), "Branch F must begin its delayed feint.");
        Assert(enemy.IsAttackFeintPending, "A feint must stay pending during its delay.");
        Assert(feintSignals == 1, "Starting the feint must emit AttackFeinted once.");
        Assert(!enemy.TryStartPatternFeint(target), "A pending feint must not emit twice.");
        enemy.ApplyCombatPatternDecision(CombatPatternRules.Evaluate(Snapshot()));
        Assert(!enemy.IsAttackFeintPending, "Leaving branch F must cancel the pending feint.");

        enemy.Free();
        target.Free();
    }

    private static void RecordActionWindow(
        CombatPatternBinder binder,
        PlayerController player,
        CombatPatternAction[] actions)
    {
        foreach (CombatPatternAction action in actions)
            binder.RecordPlayerAction(player, action);
    }

    private void Assert(bool condition, string message)
    {
        _cases++;
        if (condition)
            return;

        _failures++;
        GD.PushError(message);
    }

    private static CombatPatternSnapshot Snapshot(
        int perfectParryStreak = 0,
        long headOrPartHits = 0,
        long totalPlayerHits = 0,
        int playerCount = 1,
        bool patternReadDetected = false,
        long branchCA = 0,
        long branchCB = 0,
        long branchDA = 0,
        long branchDB = 0,
        long branchFA = 0,
        long branchFB = 0) =>
        new(
            perfectParryStreak,
            headOrPartHits,
            totalPlayerHits,
            playerCount,
            patternReadDetected,
            branchCA,
            branchCB,
            branchDA,
            branchDB,
            branchFA,
            branchFB);
}
