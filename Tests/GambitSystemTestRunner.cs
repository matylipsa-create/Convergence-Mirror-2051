using Godot;

namespace ConquerOfDarkness;

public partial class GambitSystemTestRunner : Node
{
    private int _failures;
    private int _signalsReceived;

    public override void _Ready()
    {
        var gambits = new GambitSystem { Name = "GambitSystem" };
        AddChild(gambits);
        gambits.GambitRequested += OnGambitRequested;

        Check(new(1.0f, 10.0f, 1, false, false, false, false, false, 0),
            GambitAction.AttackNearbyEnemy, "nearby enemy");
        Check(new(0.35f, 30.0f, 0, false, false, false, false, false, 0),
            GambitAction.TakeCover, "low health defense");
        Check(new(0.2f, 30.0f, 0, true, false, false, false, false, 0),
            GambitAction.UseMedkit, "medkit");
        Check(new(1.0f, 30.0f, 3, false, true, false, false, false, 0),
            GambitAction.ThrowGrenade, "grouped enemies gadget");
        Check(new(1.0f, 30.0f, 3, false, false, false, false, false, 0),
            GambitAction.UseAreaAttack, "group attack");
        Check(new(1.0f, 30.0f, 1, false, false, false, false, false, 0),
            GambitAction.AttackSingleEnemy, "single enemy attack");
        Check(new(1.0f, 30.0f, 0, false, false, true, false, false, 0),
            GambitAction.UseBossTactic, "boss tactic");
        Check(new(1.0f, 30.0f, 0, false, false, false, true, false, 0),
            GambitAction.EscortVip, "VIP escort");
        Check(new(1.0f, 30.0f, 0, false, false, false, false, true, 0),
            GambitAction.SabotageObjective, "sabotage");
        Check(new(1.0f, 30.0f, 0, false, false, false, false, false, 1),
            GambitAction.CloseStarGate, "close star gate");

        var noAction = new GambitContext(1.0f, 30.0f, 0, false, false, false, false, false, 0);
        Assert(gambits.Evaluate(noAction) is null, "No-condition context unexpectedly selected a gambit.");
        Assert(gambits.TryRequestBest(new(0.2f, 30.0f, 0, true, false, false, false, false, 0)),
            "A valid gambit request was not emitted.");
        Assert(_signalsReceived == 1, "The gambit request signal was not delivered exactly once.");
        var executor = new TestGambitExecutor();
        Assert(
            gambits.TryExecuteBest(
                new(1.0f, 10.0f, 1, false, false, false, false, false, 0),
                executor,
                out GambitDecision executedDecision),
            "An executable attack gambit was rejected.");
        Assert(executor.ExecutedAction == GambitAction.AttackNearbyEnemy,
            "The attack gambit was routed to the wrong action.");
        Assert(executedDecision.Priority == 5, "The executed decision had an incorrect priority.");
        Assert(_signalsReceived == 2, "An executed gambit did not emit its signal.");
        executor.CanExecute = false;
        Assert(
            !gambits.TryExecuteBest(
                new(1.0f, 10.0f, 1, false, false, false, false, false, 0),
                executor,
                out _),
            "An unsupported gambit action was reported as executed.");

        GD.Print($"Gambit system tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases=15.");
        gambits.GambitRequested -= OnGambitRequested;
        gambits.Free();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(GambitContext context, GambitAction expected, string caseName)
    {
        GambitDecision? decision = GetNode<GambitSystem>("GambitSystem").Evaluate(context);
        Assert(decision?.Action == expected, $"Incorrect gambit selected for {caseName}.");
    }

    private void OnGambitRequested(StringName gambitId, int action, int priority)
    {
        _signalsReceived++;
        if (gambitId == "gambit_heal")
        {
            Assert(action == (int)GambitAction.UseMedkit, "Unexpected requested healing action.");
            Assert(priority == 10, "Unexpected healing priority.");
            return;
        }

        Assert(gambitId == "gambit_agro", "Unexpected gambit request ID.");
        Assert(action == (int)GambitAction.AttackNearbyEnemy, "Unexpected requested attack action.");
        Assert(priority == 5, "Unexpected attack priority.");
    }

    private void Assert(bool condition, string message)
    {
        if (!condition)
        {
            _failures++;
            GD.PushError(message);
        }
    }

    private sealed class TestGambitExecutor : IGambitActionExecutor
    {
        public bool CanExecute { get; set; } = true;
        public GambitAction ExecutedAction { get; private set; }

        public bool TryExecuteGambitAction(GambitAction action)
        {
            if (!CanExecuteGambitAction(action))
                return false;

            ExecutedAction = action;
            return true;
        }

        public bool CanExecuteGambitAction(GambitAction action) =>
            CanExecute && action == GambitAction.AttackNearbyEnemy;
    }
}
