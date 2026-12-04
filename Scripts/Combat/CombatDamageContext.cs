using Godot;
using Convergence.Core;

namespace ConquerOfDarkness;

public readonly struct CombatDamageContext
{
    public float Amount { get; }
    public string DamageType { get; }
    public Node3D? Source { get; }

    public CombatDamageContext(float amount, string damageType, Node3D? source)
    {
        Amount = amount;
        DamageType = damageType;
        Source = source;
    }
}

public interface ICombatDamageContextReceiver
{
    void ApplyDamageContext(CombatDamageContext context);
}

internal static class CombatDamageReceiverDispatcher
{
    public static void Dispatch(Node? collider, CombatDamageContext context)
    {
        if (collider is null)
            return;

        Node? current = collider;
        while (current is not null)
        {
            if (current is ICombatDamageContextReceiver contextualReceiver)
            {
                AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerHit(context.Source, collider);
                contextualReceiver.ApplyDamageContext(context);
                return;
            }

            if (current is IDamageReceiver receiver)
            {
                AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerHit(context.Source, collider);
                receiver.ApplyDamage(context.Amount);
                return;
            }

            current = current.GetParent();
        }
    }
}
