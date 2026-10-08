using Godot;
using ConquerOfDarkness;

namespace Sinerys.Vision.Progression.Effects;

[GlobalClass]
public partial class AnomalyEffect : MutagenEffect
{
    protected override string GetMutagenId() => "mutagen_anomaly";

    protected override void OnApply()
    {
        float radiusMultiplier = GetModifier("radiusMultiplier", 1.0f);
        float damageMultiplier = GetModifier("damageMultiplier", 1.0f);
        float damage = Level.Damage * damageMultiplier;
        float radius = Level.Radius * radiusMultiplier;

        int portalCount = Mathf.Clamp(Mathf.RoundToInt(GetModifier("portalCount", 1.0f)), 1, 2);
        for (int portal = 0; portal < portalCount; portal++)
        {
            float offset = (portal - (portalCount - 1) * 0.5f) * radius * 0.5f;
            Vector3 origin = Player.GlobalPosition + Player.GlobalBasis.X * offset;
            System.RequestAnomalyBreach(origin, radius, damage, Level.Duration);
        }
        foreach (Node node in Player.GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is not Node3D enemy ||
                Player.GlobalPosition.DistanceTo(enemy.GlobalPosition) > radius)
            {
                continue;
            }

            DamageTarget(enemy, damage);
            if (GetModifier("evePerAbsorbedEnemy") > 0.0f &&
                !string.IsNullOrEmpty(System.ActiveMutagenId))
            {
                System.TryRestoreEve(GetModifier("evePerAbsorbedEnemy"));
            }
        }
    }

    private static void DamageTarget(Node target, float damage)
    {
        for (Node? current = target; current is not null; current = current.GetParent())
        {
            if (current is IDamageReceiver receiver)
            {
                receiver.ApplyDamage(damage);
                return;
            }
        }
    }
}
