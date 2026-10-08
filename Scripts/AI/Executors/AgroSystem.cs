using System.Linq;
using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class AgroSystem : GambitExecutor
{
    public override StringName ExecutorId => "agro";
    protected override GambitAction HandledAction => GambitAction.AttackNearbyEnemy;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        Node3D? target = GetEnemies(context)
            .Where(enemy => GodotObject.IsInstanceValid(enemy))
            .OrderByDescending(GetThreatScore)
            .ThenBy(enemy => context.Npc.GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition))
            .FirstOrDefault();
        if (target is null)
            return false;

        context.Npc.SetMeta("GambitPriorityTarget", target.GetPath());
        context.SetTarget?.Invoke(target);
        GetNavigationAgentTarget(context.Npc, target.GlobalPosition);
        return true;
    }

    private static float GetThreatScore(Node3D enemy)
    {
        if (enemy.HasMeta("ThreatScore"))
        {
            Variant score = enemy.GetMeta("ThreatScore");
            if (score.VariantType is Variant.Type.Float or Variant.Type.Int)
                return score.AsSingle();
        }

        if (enemy is EnemyController controller)
            return controller.AttackDamage + controller.CalculateAggression() * 10.0f;
        return enemy.HasMeta("IsAttacking") && enemy.GetMeta("IsAttacking").AsBool() ? 1.0f : 0.0f;
    }
}
