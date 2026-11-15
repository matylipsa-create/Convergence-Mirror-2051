using System.Collections.Generic;
using Godot;
using ConquerOfDarkness;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class GrenadeSystem : GambitExecutor
{
    public override StringName ExecutorId => "grenade";
    protected override GambitAction HandledAction => GambitAction.ThrowGrenade;

    [Export(PropertyHint.Range, "1,10,1")]
    public int MinimumTargets { get; set; } = 3;

    [Export(PropertyHint.Range, "0.0,100.0,0.1")]
    public float KnockbackImpulse { get; set; } = 8.0f;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        if (!context.GrenadeAvailable || !float.IsFinite(context.GrenadeRadius) ||
            context.GrenadeRadius <= 0.0f || !float.IsFinite(context.GrenadeDamage) ||
            context.GrenadeDamage <= 0.0f ||
            !float.IsFinite(KnockbackImpulse) || KnockbackImpulse < 0.0f ||
            !context.Npc.IsInsideTree())
        {
            return false;
        }

        var candidates = new Dictionary<ulong, Node3D>();
        foreach (Node3D enemy in GetEnemies(context))
        {
            if (enemy == context.Npc ||
                !GodotObject.IsInstanceValid(enemy) ||
                !enemy.IsInsideTree() ||
                enemy.GlobalPosition.DistanceSquaredTo(context.Npc.GlobalPosition) >
                    context.GrenadeRadius * context.GrenadeRadius)
            {
                continue;
            }

            candidates.TryAdd(enemy.GetInstanceId(), enemy);
        }

        if (candidates.Count < Mathf.Max(1, MinimumTargets))
            return false;

        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = new SphereShape3D { Radius = context.GrenadeRadius },
            Transform = new Transform3D(Basis.Identity, context.Npc.GlobalPosition),
            CollisionMask = uint.MaxValue,
            Exclude = new Godot.Collections.Array<Rid>(),
            CollideWithAreas = true,
            CollideWithBodies = true
        };
        if (context.Npc is CollisionObject3D sourceCollision)
            query.Exclude.Add(sourceCollision.GetRid());

        int maxResults = Mathf.Clamp(candidates.Count * 4, 32, 512);
        var targets = new Dictionary<ulong, (Node3D Target, IDamageReceiver Receiver, float Falloff)>();
        foreach (Godot.Collections.Dictionary result in
            context.Npc.GetWorld3D().DirectSpaceState.IntersectShape(query, maxResults))
        {
            if (!result.TryGetValue("collider", out Variant colliderValue) ||
                colliderValue.AsGodotObject() is not Node collider ||
                !TryResolveTarget(collider, candidates, out Node3D? target, out IDamageReceiver? receiver) ||
                target is null || receiver is null)
            {
                continue;
            }

            float distance = context.Npc.GlobalPosition.DistanceTo(target.GlobalPosition);
            float falloff = Mathf.Max(0.0f, 1.0f - distance / context.GrenadeRadius);
            if (falloff <= 0.0f)
                continue;

            ulong targetId = target.GetInstanceId();
            if (!targets.ContainsKey(targetId))
                targets.Add(targetId, (target, receiver, falloff));
        }

        if (targets.Count < Mathf.Max(1, MinimumTargets))
            return false;

        if (!TryConsumeGrenade(context))
            return false;

        Vector3 center = context.Npc.GlobalPosition;
        foreach ((Node3D target, IDamageReceiver receiver, float falloff) in targets.Values)
        {
            if (!GodotObject.IsInstanceValid(target))
                continue;

            receiver.ApplyDamage(context.GrenadeDamage * falloff);
            if (target is EnemyController enemy && KnockbackImpulse > 0.0f)
            {
                Vector3 direction = target.GlobalPosition - center;
                direction = direction.LengthSquared() <= 0.000001f
                    ? Vector3.Up
                    : (direction.Normalized() + Vector3.Up * 0.25f).Normalized();
                enemy.ApplyImpulse(direction * KnockbackImpulse * falloff);
            }
        }

        foreach (Node node in GetTree().GetNodesInGroup("FluidSwarms"))
        {
            if (node is FluidSwarmController swarm)
            {
                swarm.OnExplosionImpact(
                    center,
                    context.GrenadeRadius,
                    context.GrenadeDamage);
            }
        }

        context.Npc.SetMeta("GambitLastGrenadePosition", center);
        return true;
    }

    private static bool TryResolveTarget(
        Node collider,
        Dictionary<ulong, Node3D> candidates,
        out Node3D? target,
        out IDamageReceiver? receiver)
    {
        target = null;
        receiver = null;
        Node? current = collider;
        while (current is not null)
        {
            receiver ??= current as IDamageReceiver;
            if (current is Node3D node &&
                candidates.TryGetValue(node.GetInstanceId(), out Node3D? candidate))
            {
                target = candidate;
                receiver ??= candidate as IDamageReceiver;
                return receiver is not null;
            }

            current = current.GetParent();
        }

        return false;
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
