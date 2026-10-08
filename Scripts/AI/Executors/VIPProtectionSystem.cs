using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class VIPProtectionSystem : GambitExecutor
{
    public override StringName ExecutorId => "vip_protection";
    protected override GambitAction HandledAction => GambitAction.EscortVip;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        // TODO: Connect VIP threat assessment, escort formations, and extraction behavior.
        return false;
    }
}
