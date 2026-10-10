using System.Linq;
using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class GrenadeSystem : GambitExecutor
{
    public override StringName ExecutorId => "grenade";
    protected override GambitAction HandledAction => GambitAction.ThrowGrenade;

    [Export(PropertyHint.Range, "1,10,1")]
    public int MinimumTargets { get; set; } = 3;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        if (!context.GrenadeAvailable || !float.IsFinite(context.GrenadeRadius) ||
            context.GrenadeRadius <= 0.0f || !float.IsFinite(context.GrenadeDamage) ||
            context.GrenadeDamage <= 0.0f)
        {
            return false;
        }

        Node3D[] targets = GetEnemies(context)
            .Where(enemy => enemy != context.Npc &&
                GodotObject.IsInstanceValid(enemy) &&
                enemy.GlobalPosition.DistanceSquaredTo(context.Npc.GlobalPosition) <=
                context.GrenadeRadius * context.GrenadeRadius)
            .Distinct()
            .ToArray();
        if (targets.Length < Mathf.Max(1, MinimumTargets))
            return false;

        if (!TryConsumeGrenade(context))
            return false;

        foreach (Node3D target in targets)
        {
            if (target is IDamageReceiver receiver)
                receiver.ApplyDamage(context.GrenadeDamage);
        }

        foreach (Node node in GetTree().GetNodesInGroup("FluidSwarms"))
        {
            if (node is ConquerOfDarkness.FluidSwarmController swarm)
            {
                swarm.OnExplosionImpact(
                    context.Npc.GlobalPosition,
                    context.GrenadeRadius,
                    context.GrenadeDamage);
            }
        }

        context.Npc.SetMeta("GambitLastGrenadePosition", context.Npc.GlobalPosition);
        return true;
    }

    private static bool TryConsumeGrenade(GambitExecutorContext context)
    {
        if (context.ConsumeGrenade is not null)
            return context.ConsumeGrenade();
        if (!context.Npc.HasMeta("GrenadeCount"))
            return false;

        int count = context.Npc.GetMeta("GrenadeCount").AsInt32();
        if (count <= 0)
            return false;

        context.Npc.SetMeta("GrenadeCount", count - 1);
        return true;
    }
}
