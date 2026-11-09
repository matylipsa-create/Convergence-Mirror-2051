using System;
using Godot;
using ConquerOfDarkness;
using Convergence.Visuals;
using Sinerys.Vision.Combat;
using PlayerController = ConquerOfDarkness.PlayerController;

namespace Convergence.Modes.Horde;

[GlobalClass]
public partial class HordeMutatorManager : Node
{
    public enum Mutator
    {
        ExplosiveEnemies,
        LowGravity,
        GlassCannon
    }

    [Export(PropertyHint.Range, "1.0,12.0,0.5")]
    public float ExplosionRadius { get; set; } = 4.0f;

    [Export(PropertyHint.Range, "1.0,100.0,1.0")]
    public float ExplosionDamage { get; set; } = 20.0f;

    public Mutator CurrentMutator { get; private set; }

    public override void _Ready()
    {
        if (!float.IsFinite(ExplosionRadius) || ExplosionRadius <= 0.0f ||
            !float.IsFinite(ExplosionDamage) || ExplosionDamage < 0.0f)
        {
            throw new InvalidOperationException("Horde mutator settings are invalid.");
        }
    }

    public void RollMutator()
    {
        CurrentMutator = (Mutator)GD.RandRange(0, 2);
        string announcement = CurrentMutator switch
        {
            Mutator.ExplosiveEnemies => "EXPLOSIVE ENEMIES // hostiles burst on death",
            Mutator.LowGravity => "LOW GRAVITY // aerial movement enhanced",
            Mutator.GlassCannon => "GLASS CANNON // double damage dealt and received",
            _ => throw new InvalidOperationException($"Unsupported mutator: {CurrentMutator}.")
        };
        GD.Print($"[Mutator] {announcement}");
    }

    public void ApplyToPlayer(PlayerController player)
    {
        ArgumentNullException.ThrowIfNull(player);
        player.SetHordeMutatorModifiers(
            CurrentMutator == Mutator.GlassCannon ? 2.0f : 1.0f,
            CurrentMutator == Mutator.GlassCannon ? 2.0f : 1.0f,
            CurrentMutator == Mutator.LowGravity ? 0.55f : 1.0f);
    }

    public void ApplyEnemyDeath(Vector3 position, PlayerController? player)
    {
        if (CurrentMutator != Mutator.ExplosiveEnemies || player is null ||
            !GodotObject.IsInstanceValid(player))
        {
            return;
        }

        GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem")?.Emit(position, Vector3.Up, 24);
        if (position.DistanceSquaredTo(player.GlobalPosition) <= ExplosionRadius * ExplosionRadius)
            player.ApplyDamageOfType(ExplosionDamage, CombatDamageTypes.Physical);
    }
}
