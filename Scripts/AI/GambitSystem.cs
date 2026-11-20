using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum GambitAction
{
    AttackNearbyEnemy,
    TakeCover,
    UseMedkit,
    ThrowGrenade,
    UseAreaAttack,
    AttackSingleEnemy,
    UseBossTactic,
    EscortVip,
    SabotageObjective,
    CloseStarGate,
    DefendAlly,
    AegisRegroup,
    AegisDefendPilot,
    AegisEngageThreat,
    AegisFollowPilot,
    AegisHoldPosition
}

public readonly record struct GambitContext(
    float PlayerHealthRatio,
    float NearestEnemyDistance,
    int NearbyEnemyCount,
    bool MedkitAvailable,
    bool GadgetAvailable,
    bool BossPresent,
    bool VipNeedsEscort,
    bool SabotageTargetAvailable,
    int OpenStarGateCount)
{
    public string NpcId { get; init; } = "legacy";
    public float MemoryPriorityModifier { get; init; }
    public MemoryComponent? Memory { get; init; }
    public bool AllyUnderAttack { get; init; }
    public float PilotDistance { get; init; }
    public bool AegisHasPilot { get; init; }
    public bool AegisNeedsRegroup { get; init; }
    public float AegisEngageRange { get; init; } = 20.0f;
    public float AegisFollowDistance { get; init; } = 5.0f;
    public Func<GambitAction, float>? CorePriorityModifier { get; init; }
}

public readonly record struct GambitDecision(
    StringName Id,
    GambitAction Action,
    int Priority)
{
    public float Score { get; init; } = Priority;
    public string NpcId { get; init; } = "legacy";
}

public readonly record struct GambitDecisionLogEntry(
    StringName ActionId,
    float Score,
    StringName NpcId,
    ulong TimestampUsec);

public interface IGambitActionExecutor
{
    bool CanExecuteGambitAction(GambitAction action);
    bool TryExecuteGambitAction(GambitAction action);
}

[GlobalClass]
public partial class GambitSystem : Node
{
    private const ulong EvaluationIntervalUsec = 500_000;
    private const int MaximumDecisionLogEntries = 100;

    private readonly record struct Rule(
        StringName Id,
        GambitAction Action,
        int Priority,
        float CooldownSeconds,
        Func<GambitContext, bool> Condition);

    private static readonly Rule[] Rules =
    {
        new("gambit_agro", GambitAction.AttackNearbyEnemy, 6, 1.0f,
            context => context.NearbyEnemyCount > 0 && context.NearestEnemyDistance < 15.0f),
        new("gambit_defense", GambitAction.TakeCover, 8, 3.0f,
            context => context.PlayerHealthRatio < 0.4f),
        new("gambit_heal", GambitAction.UseMedkit, 10, 10.0f,
            context => context.PlayerHealthRatio < 0.3f && context.MedkitAvailable),
        new("gambit_gadget", GambitAction.ThrowGrenade, 7, 8.0f,
            context => context.NearbyEnemyCount >= 3 && context.GadgetAvailable),
        new("gambit_group_attack", GambitAction.UseAreaAttack, 7, 3.0f,
            context => context.NearbyEnemyCount >= 3),
        new("gambit_solo_attack", GambitAction.AttackSingleEnemy, 5, 1.0f,
            context => context.NearbyEnemyCount == 1),
        new("gambit_boss", GambitAction.UseBossTactic, 9, 5.0f,
            context => context.BossPresent),
        new("gambit_defend_ally", GambitAction.DefendAlly, 8, 2.0f,
            context => context.AllyUnderAttack),
        new("gambit_vip_escort", GambitAction.EscortVip, 4, 5.0f,
            context => context.VipNeedsEscort),
        new("gambit_sabotage", GambitAction.SabotageObjective, 3, 5.0f,
            context => context.SabotageTargetAvailable),
        new("gambit_close_star_gate", GambitAction.CloseStarGate, 2, 5.0f,
            context => context.OpenStarGateCount > 0),
        new("core_gambit_regroup", GambitAction.AegisRegroup, 9, 0.6f,
            context => context.AegisHasPilot && context.AegisNeedsRegroup),
        new("core_gambit_defend_pilot", GambitAction.AegisDefendPilot, 10, 0.7f,
            context => context.AegisHasPilot && context.AllyUnderAttack && context.NearbyEnemyCount > 0),
        new("core_gambit_engage_threat", GambitAction.AegisEngageThreat, 7, 0.8f,
            context => context.AegisHasPilot &&
                context.NearbyEnemyCount > 0 &&
                context.NearestEnemyDistance <= context.AegisEngageRange),
        new("core_gambit_follow_pilot", GambitAction.AegisFollowPilot, 4, 0.5f,
            context => context.AegisHasPilot && context.PilotDistance > context.AegisFollowDistance),
        new("core_gambit_hold_position", GambitAction.AegisHoldPosition, 1, 1.0f,
            context => context.AegisHasPilot && context.NearbyEnemyCount == 0 &&
                context.PilotDistance <= context.AegisFollowDistance)
    };

    private readonly Dictionary<string, ulong> _lastEvaluationUsec = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _lastActionUsec = new(StringComparer.Ordinal);
    private readonly Queue<GambitDecisionLogEntry> _decisionLog = new();
    private ulong _simulationUsec;

    [Signal]
    public delegate void GambitRequestedEventHandler(StringName gambitId, int action, int priority);

    [Signal]
    public delegate void DecisionMadeEventHandler(StringName actionId, float score, StringName npcId);

    public IReadOnlyCollection<GambitDecisionLogEntry> DecisionLog => _decisionLog.ToArray();

    public override void _Process(double delta)
    {
        if (delta > 0.0)
            _simulationUsec += (ulong)(delta * 1_000_000.0);
    }

    public GambitDecision? Evaluate(in GambitContext context) =>
        Evaluate(in context, null, context.NpcId, applyCooldowns: false);

    public GambitDecision? EvaluateForNpc(string npcId, in GambitContext context)
    {
        if (string.IsNullOrWhiteSpace(npcId))
            throw new ArgumentException("NPC id cannot be empty.", nameof(npcId));

        ulong now = _simulationUsec;
        if (_lastEvaluationUsec.TryGetValue(npcId, out ulong previous) &&
            now >= previous && now - previous < EvaluationIntervalUsec)
        {
            return null;
        }

        _lastEvaluationUsec[npcId] = now;
        GambitDecision? decision = Evaluate(
            in context,
            executor: null,
            npcId,
            applyCooldowns: true);
        if (decision is { } selected)
            RecordDecision(selected, now);
        return decision;
    }

    public GambitDecision? EvaluateForNpc(Node npc, in GambitContext context)
    {
        ArgumentNullException.ThrowIfNull(npc);
        EnsureNpcValid(npc);

        string npcId = GetNpcId(npc);
        GambitContext npcContext = ApplyNpcMemory(npc, in context);
        return EvaluateForNpc(npcId, in npcContext);
    }

    public bool TryRequestBest(in GambitContext context)
        => TryRequestBestForNpc(context.NpcId, in context);

    public bool TryRequestBestForNpc(string npcId, in GambitContext context)
    {
        GambitDecision? decision = EvaluateForNpc(npcId, in context);
        if (decision is not { } selected)
            return false;

        EmitRequested(selected);
        return true;
    }

    public bool TryRequestBestForNpc(Node npc, in GambitContext context)
    {
        ArgumentNullException.ThrowIfNull(npc);
        EnsureNpcValid(npc);
        GambitContext npcContext = ApplyNpcMemory(npc, in context);
        return TryRequestBestForNpc(GetNpcId(npc), in npcContext);
    }

    public bool TryExecuteBest(
        in GambitContext context,
        IGambitActionExecutor executor,
        out GambitDecision executedDecision)
        => TryExecuteBestForNpc(context.NpcId, in context, executor, out executedDecision);

    public bool TryExecuteBestForNpc(
        string npcId,
        in GambitContext context,
        IGambitActionExecutor executor,
        out GambitDecision executedDecision)
    {
        ArgumentNullException.ThrowIfNull(executor);
        GambitDecision? decision = EvaluateForNpc(npcId, in context, executor);
        if (decision is not { } selected || !executor.TryExecuteGambitAction(selected.Action))
        {
            executedDecision = default;
            return false;
        }

        executedDecision = selected;
        _lastActionUsec[ActionKey(npcId, selected.Action)] = _simulationUsec;
        EmitRequested(selected);
        return true;
    }

    public bool TryExecuteBestForNpc(
        Node npc,
        in GambitContext context,
        IGambitActionExecutor executor,
        out GambitDecision executedDecision)
    {
        ArgumentNullException.ThrowIfNull(npc);
        EnsureNpcValid(npc);
        GambitContext npcContext = ApplyNpcMemory(npc, in context);
        return TryExecuteBestForNpc(
            GetNpcId(npc),
            in npcContext,
            executor,
            out executedDecision);
    }

    private GambitDecision? EvaluateForNpc(
        string npcId,
        in GambitContext context,
        IGambitActionExecutor? executor = null)
    {
        if (string.IsNullOrWhiteSpace(npcId))
            throw new ArgumentException("NPC id cannot be empty.", nameof(npcId));

        ulong now = _simulationUsec;
        if (_lastEvaluationUsec.TryGetValue(npcId, out ulong previous) &&
            now >= previous && now - previous < EvaluationIntervalUsec)
        {
            return null;
        }

        _lastEvaluationUsec[npcId] = now;
        GambitDecision? decision = Evaluate(in context, executor, npcId, applyCooldowns: true);
        if (decision is { } selected)
            RecordDecision(selected, now);
        return decision;
    }

    private GambitDecision? Evaluate(
        in GambitContext context,
        IGambitActionExecutor? executor,
        string npcId,
        bool applyCooldowns)
    {
        Rule? bestRule = null;
        float bestScore = float.NegativeInfinity;
        ulong bestActionAge = 0;
        ulong now = _simulationUsec;
        foreach (Rule rule in Rules)
        {
            if (!rule.Condition(context) ||
                (executor is not null && !executor.CanExecuteGambitAction(rule.Action)))
                continue;

            float memoryModifier = context.Memory?.GetPriorityModifier(rule.Action) ?? 0.0f;
            float score = Mathf.Clamp(
                rule.Priority + context.MemoryPriorityModifier + memoryModifier +
                (context.CorePriorityModifier?.Invoke(rule.Action) ?? 0.0f),
                1.0f,
                10.0f);
            string key = ActionKey(npcId, rule.Action);
            ulong age = _lastActionUsec.TryGetValue(key, out ulong lastAction) && now >= lastAction
                ? now - lastAction
                : ulong.MaxValue;
            if (applyCooldowns && age < (ulong)(rule.CooldownSeconds * 1_000_000.0f))
                continue;

            if (bestRule is null || score > bestScore || (Mathf.IsEqualApprox(score, bestScore) && age > bestActionAge))
            {
                bestRule = rule;
                bestScore = score;
                bestActionAge = age;
            }
        }

        if (bestRule is not { } selected)
            return null;

        return new GambitDecision(selected.Id, selected.Action, selected.Priority)
        {
            Score = bestScore,
            NpcId = npcId
        };
    }

    private void RecordDecision(GambitDecision decision, ulong timestamp)
    {
        _decisionLog.Enqueue(new GambitDecisionLogEntry(
            decision.Id,
            decision.Score,
            new StringName(decision.NpcId),
            timestamp));
        while (_decisionLog.Count > MaximumDecisionLogEntries)
            _decisionLog.Dequeue();

        EmitSignal(SignalName.DecisionMade, decision.Id, decision.Score, new StringName(decision.NpcId));
    }

    private void EmitRequested(GambitDecision decision)
    {
        EmitSignal(SignalName.GambitRequested, decision.Id, (int)decision.Action, decision.Priority);
    }

    private static string ActionKey(string npcId, GambitAction action) => $"{npcId}:{action}";

    private static string GetNpcId(Node npc) =>
        string.IsNullOrWhiteSpace(npc.Name.ToString())
            ? npc.GetInstanceId().ToString()
            : npc.Name.ToString();

    private static GambitContext ApplyNpcMemory(Node npc, in GambitContext context)
    {
        MemoryComponent? memory = npc.GetNodeOrNull<MemoryComponent>("MemoryComponent");
        return memory is null ? context : context with { Memory = memory };
    }

    private static void EnsureNpcValid(Node npc)
    {
        if (!GodotObject.IsInstanceValid(npc))
            throw new ArgumentException("NPC is no longer valid.", nameof(npc));
    }
}
