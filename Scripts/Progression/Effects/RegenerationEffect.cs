using Godot;
using ConquerOfDarkness;

namespace Sinerys.Vision.Progression.Effects;

[GlobalClass]
public partial class RegenerationEffect : MutagenEffect
{
    protected override string GetMutagenId() => "mutagen_regeneration";

    public override void _Process(double delta)
    {
        if (Player.IsDead)
            return;

        float healingMultiplier = GetModifier("healingMultiplier", 1.0f);
        Player.Heal(Level.HpPerSecond * healingMultiplier * (float)delta);
    }

    public float HealRevivedAlly(PlayerController ally)
    {
        if (GetModifier("allyHealOnRevive") <= 0.0f || ally.IsDead)
            return 0.0f;

        return ally.Heal(GetModifier("allyHealOnRevive"));
    }
}
