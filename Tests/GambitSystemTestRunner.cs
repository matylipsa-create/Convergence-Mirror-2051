using Godot;

namespace ConquerOfDarkness;

public partial class GambitSystemTestRunner : Node
{
    private int _failures;
    private int _signalsReceived;
    private int _decisionsReceived;

    public override void _Ready()
    {
        var gambits = new GambitSystem { Name = "GambitSystem" };
        AddChild(gambits);
        gambits.GambitRequested += OnGambitRequested;
        gambits.DecisionMade += OnDecisionMade;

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
        Check(new(0.2f, 10.0f, 1, true, false, true, false, false, 0),
            GambitAction.UseMedkit, "highest utility priority");

        var noAction = new GambitContext(1.0f, 30.0f, 0, false, false, false, false, false, 0);
        Assert(gambits.Evaluate(noAction) is null, "No-condition context unexpectedly selected a gambit.");
        Assert(gambits.TryRequestBest(
                new GambitContext(0.2f, 30.0f, 0, true, false, false, false, false, 0)
                { NpcId = "request-npc" }),
            "A valid gambit request was not emitted.");
        Assert(_signalsReceived == 1, "The gambit request signal was not delivered exactly once.");
        var executor = new TestGambitExecutor();
        Assert(
            gambits.TryExecuteBest(
                new GambitContext(1.0f, 10.0f, 1, false, false, false, false, false, 0)
                { NpcId = "execution-npc" },
                executor,
                out GambitDecision executedDecision),
            "An executable attack gambit was rejected.");
        Assert(executor.ExecutedAction == GambitAction.AttackNearbyEnemy,
            "The attack gambit was routed to the wrong action.");
        Assert(executedDecision.Priority == 6, "The executed decision had an incorrect priority.");
        Assert(_signalsReceived == 2, "An executed gambit did not emit its signal.");
        Assert(_decisionsReceived >= 2, "DecisionMade was not emitted for selected actions.");
        executor.CanExecute = false;
        Assert(
            !gambits.TryExecuteBest(
                new GambitContext(1.0f, 10.0f, 1, false, false, false, false, false, 0)
                { NpcId = "blocked-execution-npc" },
                executor,
                out _),
            "An unsupported gambit action was reported as executed.");

        var scheduled = new GambitSystem { Name = "ScheduledGambitSystem" };
        AddChild(scheduled);
        GambitContext scheduledContext = new(1.0f, 10.0f, 1, false, false, false, false, false, 0);
        Assert(scheduled.EvaluateForNpc("npc-a", scheduledContext) is not null,
            "First scheduled NPC evaluation was skipped.");
        Assert(scheduled.EvaluateForNpc("npc-a", scheduledContext) is null,
            "NPC evaluations were not throttled to the 0.5-second window.");
        Assert(scheduled.EvaluateForNpc("npc-b", scheduledContext) is not null,
            "One NPC's evaluation window incorrectly throttled another NPC.");

        var memoryNpc = new Node3D { Name = "memory_npc" };
        var memory = new MemoryComponent { Name = "MemoryComponent" };
        memoryNpc.AddChild(memory);
        AddChild(memoryNpc);
        memory.RecordDamage(60.0f);
        GambitContext coverContext = new(0.35f, 30.0f, 0, false, false, false, false, false, 0);
        GambitDecision? memoryDecision = scheduled.EvaluateForNpc(memoryNpc, coverContext);
        Assert(memoryDecision?.Action == GambitAction.TakeCover &&
            memoryDecision.Value.Score > memoryDecision.Value.Priority,
            "NPC memory did not raise the Gambit utility score.");

        var logProbe = new GambitSystem { Name = "DecisionLogProbe" };
        AddChild(logProbe);
        for (int index = 0; index < 105; index++)
            logProbe.EvaluateForNpc($"npc-{index}", scheduledContext);
        Assert(logProbe.DecisionLog.Count == 100, "DecisionLog did not retain exactly the latest 100 entries.");

        GD.Print($"Gambit system tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases=19.");
        gambits.DecisionMade -= OnDecisionMade;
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
        Assert(priority == 6, "Unexpected attack priority.");
    }

    private void OnDecisionMade(StringName actionId, float score, StringName npcId)
    {
        _decisionsReceived++;
        Assert(score is >= 1.0f and <= 10.0f, "Decision score was outside the 1-10 range.");
        Assert(!npcId.IsEmpty, "Decision did not contain an NPC id.");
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
