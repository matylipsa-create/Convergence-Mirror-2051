using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class DefendSystem : GambitExecutor
{
    public override StringName ExecutorId => "defend";
    protected override GambitAction HandledAction => GambitAction.DefendAlly;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        if (context.AttackedAlly is not { } ally || !GodotObject.IsInstanceValid(ally))
            return false;

        context.Npc.SetMeta("GambitDefendAlly", ally.GetPath());
        context.ProtectAlly?.Invoke(ally);
        context.SetTarget?.Invoke(ally);
        GetNavigationAgentTarget(context.Npc, ally.GlobalPosition);
        return true;
    }
}
