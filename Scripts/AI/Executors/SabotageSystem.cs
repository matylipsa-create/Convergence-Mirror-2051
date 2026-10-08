using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class SabotageSystem : GambitExecutor
{
    public override StringName ExecutorId => "sabotage";
    protected override GambitAction HandledAction => GambitAction.SabotageObjective;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        // TODO: Define objective sabotage interactions and their completion contract.
        return false;
    }
}
