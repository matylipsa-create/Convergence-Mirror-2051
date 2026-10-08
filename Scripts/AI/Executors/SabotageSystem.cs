using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class SabotageSystem : GambitExecutor
{
    public override StringName ExecutorId => "sabotage";
    protected override GambitAction HandledAction => GambitAction.SabotageObjective;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        if (context.Objective is not { } objective || !GodotObject.IsInstanceValid(objective))
            return false;

        if (!GodotObject.IsInstanceValid(context.Npc) || !context.Npc.IsInsideTree())
            return false;

        float distance = context.Npc.GlobalPosition.DistanceTo(objective.GlobalPosition);

        if (distance > 2.0f)
        {
            GetNavigationAgentTarget(context.Npc, objective.GlobalPosition);
            return true;
        }

        objective.SetMeta("SabotageProgress", objective.GetMeta("SabotageProgress", 0).AsInt32() + 1);
        if (objective.HasMeta("SabotageProgress") &&
            objective.GetMeta("SabotageProgress").AsInt32() >= 3)
        {
            objective.SetMeta("SabotageComplete", true);
        }

        return true;
    }
}
