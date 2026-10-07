using System;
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
    CloseStarGate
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
    int OpenStarGateCount);

public readonly record struct GambitDecision(
    StringName Id,
    GambitAction Action,
    int Priority);

public interface IGambitActionExecutor
{
    bool CanExecuteGambitAction(GambitAction action);
    bool TryExecuteGambitAction(GambitAction action);
}

[GlobalClass]
public partial class GambitSystem : Node
{
    private readonly record struct Rule(
        StringName Id,
        GambitAction Action,
        int Priority,
        Func<GambitContext, bool> Condition);

    private static readonly Rule[] Rules =
    {
        new("gambit_agro", GambitAction.AttackNearbyEnemy, 5,
            context => context.NearbyEnemyCount > 0 && context.NearestEnemyDistance < 15.0f),
        new("gambit_defense", GambitAction.TakeCover, 8,
            context => context.PlayerHealthRatio < 0.4f),
        new("gambit_heal", GambitAction.UseMedkit, 10,
            context => context.PlayerHealthRatio < 0.3f && context.MedkitAvailable),
        new("gambit_gadget", GambitAction.ThrowGrenade, 7,
            context => context.NearbyEnemyCount >= 3 && context.GadgetAvailable),
        new("gambit_group_attack", GambitAction.UseAreaAttack, 6,
            context => context.NearbyEnemyCount >= 3),
        new("gambit_solo_attack", GambitAction.AttackSingleEnemy, 4,
            context => context.NearbyEnemyCount == 1),
        new("gambit_boss", GambitAction.UseBossTactic, 9,
            context => context.BossPresent),
        new("gambit_vip_escort", GambitAction.EscortVip, 3,
            context => context.VipNeedsEscort),
        new("gambit_sabotage", GambitAction.SabotageObjective, 2,
            context => context.SabotageTargetAvailable),
        new("gambit_close_star_gate", GambitAction.CloseStarGate, 1,
            context => context.OpenStarGateCount > 0)
    };

    [Signal]
    public delegate void GambitRequestedEventHandler(StringName gambitId, int action, int priority);

    public GambitDecision? Evaluate(in GambitContext context)
    {
        return Evaluate(in context, null);
    }

    private static GambitDecision? Evaluate(
        in GambitContext context,
        IGambitActionExecutor? executor)
    {
        Rule? bestRule = null;
        foreach (Rule rule in Rules)
        {
            if (rule.Condition(context) &&
                (executor is null || executor.CanExecuteGambitAction(rule.Action)) &&
                (bestRule is null || rule.Priority > bestRule.Value.Priority))
            {
                bestRule = rule;
            }
        }

        return bestRule is { } selected
            ? new GambitDecision(selected.Id, selected.Action, selected.Priority)
            : null;
    }

    public bool TryRequestBest(in GambitContext context)
    {
        GambitDecision? decision = Evaluate(context);
        if (decision is not { } selected)
            return false;

        EmitSignal(
            SignalName.GambitRequested,
            selected.Id,
            (int)selected.Action,
            selected.Priority);
        return true;
    }

    public bool TryExecuteBest(
        in GambitContext context,
        IGambitActionExecutor executor,
        out GambitDecision executedDecision)
    {
        ArgumentNullException.ThrowIfNull(executor);
        GambitDecision? decision = Evaluate(in context, executor);
        if (decision is not { } selected ||
            !executor.TryExecuteGambitAction(selected.Action))
        {
            executedDecision = default;
            return false;
        }

        executedDecision = selected;
        EmitSignal(
            SignalName.GambitRequested,
            selected.Id,
            (int)selected.Action,
            selected.Priority);
        return true;
    }
}
