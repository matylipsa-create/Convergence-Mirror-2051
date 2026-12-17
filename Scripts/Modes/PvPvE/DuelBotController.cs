using System;
using Godot;
using ConquerOfDarkness;

namespace Sinerys.Vision.Modes.PvPvE;

[GlobalClass]
public partial class DuelBotController : EnemyController, IDamageReceiver
{
    private HitscanWeaponController? _weapon;
    private Node3D? _targetPlayer;
    private float _playerLookupRemaining;
    private float _fireCooldown = 0.75f;
    private float _parryCooldown = 2.0f;
    private float _parryWindow;
    private float _dodgeCooldown = 2.5f;
    private readonly RandomNumberGenerator _dodgeRandom = new();

    public override void _Ready()
    {
        MoveSpeed = 5.5f;
        StoppingDistance = 1.8f;
        AttackRange = 2.6f;
        AttackDamage = 16.0f;
        AttackCooldown = 1.4f;
        MaxHealth = 180.0f;
        PlayerGroup = "Player";
        base._Ready();
        _weapon = GetNodeOrNull<HitscanWeaponController>("Weapon")
            ?? throw new InvalidOperationException("Duel bot requires its hitscan weapon.");
        GD.Print("[DuelBot] Entrenamiento listo: el bot dispara, ataca cuerpo a cuerpo y hace parry.");
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        _fireCooldown -= (float)delta;
        _parryCooldown -= (float)delta;
        _dodgeCooldown -= (float)delta;
        _parryWindow = Mathf.Max(0.0f, _parryWindow - (float)delta);

        if (_targetPlayer is null ||
            !GodotObject.IsInstanceValid(_targetPlayer) ||
            !_targetPlayer.IsInsideTree())
        {
            _playerLookupRemaining -= (float)delta;
            if (_playerLookupRemaining <= 0.0f)
            {
                _targetPlayer = GetTree().GetFirstNodeInGroup("Player") as Node3D;
                _playerLookupRemaining = 0.1f;
            }
        }

        Node3D? player = _targetPlayer;
        if (player is null)
            return;

        float distanceSquared = GlobalPosition.DistanceSquaredTo(player.GlobalPosition);
        if (_dodgeCooldown <= 0.0f && distanceSquared is >= 16.0f and <= 196.0f)
        {
            Vector3 toPlayer = (player.GlobalPosition - GlobalPosition).Normalized();
            Vector3 dodgeDirection = Vector3.Up.Cross(toPlayer).Normalized();
            if (_dodgeRandom.Randf() < 0.5f)
                dodgeDirection = -dodgeDirection;

            MoveAndCollide(dodgeDirection * 0.65f);
            _dodgeCooldown = 3.0f;
        }

        if (_parryCooldown <= 0.0f && distanceSquared <= 100.0f)
        {
            _parryWindow = 0.35f;
            _parryCooldown = 3.0f;
        }

        if (_fireCooldown > 0.0f || distanceSquared > 900.0f)
            return;

        Vector3 target = player.GlobalPosition + Vector3.Up * 0.9f;
        _weapon?.Fire(target - _weapon.GlobalPosition);
        _fireCooldown = 1.8f;
    }

    void IDamageReceiver.ApplyDamage(float amount)
    {
        if (_parryWindow > 0.0f)
        {
            GD.Print("[DuelBot] Parry: el bot bloqueó el disparo.");
            return;
        }

        base.ApplyDamage(amount);
    }
}
