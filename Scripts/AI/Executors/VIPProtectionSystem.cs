using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class VIPProtectionSystem : GambitExecutor
{
    public override StringName ExecutorId => "vip_protection";
    protected override GambitAction HandledAction => GambitAction.EscortVip;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        if (context.Vip is not { } vip || !GodotObject.IsInstanceValid(vip))
            return false;

        if (!GodotObject.IsInstanceValid(context.Npc) || !context.Npc.IsInsideTree())
            return false;

        Vector3 vipPosition = vip.GlobalPosition;
        Vector3 npcPosition = context.Npc.GlobalPosition;
        float escortDistance = npcPosition.DistanceTo(vipPosition);

        if (context.ProtectAlly is { } protect)
        {
            protect(vip);
        }

        if (escortDistance > 3.0f)
        {
            GetNavigationAgentTarget(context.Npc, vipPosition);
        }

        foreach (Node3D enemy in GetEnemies(context))
        {
            if (!GodotObject.IsInstanceValid(enemy))
                continue;

            float enemyToVip = enemy.GlobalPosition.DistanceSquaredTo(vipPosition);
            if (enemyToVip < 100.0f)
            {
                Vector3 interceptPoint = vip.GlobalPosition.DirectionTo(enemy.GlobalPosition) * 2.0f;
                GetNavigationAgentTarget(context.Npc, vip.GlobalPosition + interceptPoint);
                break;
            }
        }

        return true;
    }
}
