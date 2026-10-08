using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class HealSystem : GambitExecutor
{
    public override StringName ExecutorId => "heal";
    protected override GambitAction HandledAction => GambitAction.UseMedkit;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        if (!context.MedkitAvailable ||
            !float.IsFinite(context.HealAmount) || context.HealAmount <= 0.0f)
        {
            return false;
        }

        Node3D? ally = context.InjuredAlly ?? FindMostInjuredAlly(context);
        if (ally is null || !GodotObject.IsInstanceValid(ally))
            return false;
        if (context.HealTarget is null &&
            (ally is not PlayerController player || player.Health >= player.MaxHealth))
            return false;

        if (!TryConsumeMedkit(context))
            return false;

        bool healed = context.HealTarget?.Invoke(ally, context.HealAmount)
            ?? TryHealPlayer(ally, context.HealAmount);
        if (!healed)
            return false;

        context.Npc.SetMeta("GambitLastHealedAlly", ally.GetPath());
        return true;
    }

    private static Node3D? FindMostInjuredAlly(GambitExecutorContext context)
    {
        Node3D? mostInjured = null;
        float lowestHealthRatio = 1.0f;
        foreach (Node3D ally in context.Allies)
        {
            if (!GodotObject.IsInstanceValid(ally))
                continue;

            float health;
            float maximumHealth;
            if (ally is PlayerController player)
            {
                health = player.Health;
                maximumHealth = player.MaxHealth;
            }
            else if (ally.HasMeta("Health") && ally.HasMeta("MaxHealth"))
            {
                health = ally.GetMeta("Health").AsSingle();
                maximumHealth = ally.GetMeta("MaxHealth").AsSingle();
            }
            else
            {
                continue;
            }

            if (!float.IsFinite(health) || !float.IsFinite(maximumHealth) || maximumHealth <= 0.0f)
                continue;

            float ratio = health / maximumHealth;
            if (ratio >= lowestHealthRatio)
                continue;

            lowestHealthRatio = ratio;
            mostInjured = ally;
        }

        return mostInjured;
    }

    private static bool TryConsumeMedkit(GambitExecutorContext context)
    {
        if (context.ConsumeMedkit is not null)
            return context.ConsumeMedkit();
        if (!context.Npc.HasMeta("MedkitCount"))
            return false;

        int count = context.Npc.GetMeta("MedkitCount").AsInt32();
        if (count <= 0)
            return false;

        context.Npc.SetMeta("MedkitCount", count - 1);
        return true;
    }

    private static bool TryHealPlayer(Node3D ally, float amount)
    {
        if (ally is not PlayerController player || player.Health >= player.MaxHealth)
            return false;

        player.Heal(amount);
        return player.Health > 0.0f;
    }
}
