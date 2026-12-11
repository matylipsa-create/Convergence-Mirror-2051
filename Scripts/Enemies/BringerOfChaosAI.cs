using Godot;
using System;
using ConquerOfDarkness;
using Convergence.Core;

namespace Convergence.Enemies
{
    public partial class BringerOfChaosAI : CharacterBody3D, IDamageReceiver
    {
        [Export] public float Speed = 6.0f;
        [Export] public float AttackRange = 2.5f;
        [Export] public float Damage = 25.0f;
        [Export] public float AttackCooldown = 1.5f;
        [Export] public float MaxHealth = 600.0f;

        private Node3D? _player;
        private float _attackTimer = 0f;
        private bool _isAttacking = false;
        private bool _isDefeated;

        public float CurrentHealth { get; private set; }

        public override void _Ready()
        {
            if (!float.IsFinite(MaxHealth) || MaxHealth <= 0.0f)
                throw new InvalidOperationException("Bringer of Chaos health must be finite and positive.");

            CurrentHealth = MaxHealth;
            AddToGroup("Enemies");
            // Buscar al jugador en el grupo "Player"
            _player = GetTree().GetFirstNodeInGroup("Player") as Node3D;
            if (_player == null)
                GD.PrintErr("[BringerOfChaos] No se encontró al jugador en el grupo 'Player'.");
            else
                GD.Print("[BringerOfChaos] Clon del 2052 desplegado. Buscando objetivo.");
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_player == null || !IsInstanceValid(_player)) return;

            Vector3 direction = (_player!.GlobalPosition - GlobalPosition).Normalized();
            float distance = GlobalPosition.DistanceTo(_player.GlobalPosition);

            // Movimiento y ataque
            if (distance > AttackRange)
            {
                Velocity = direction * Speed;
                MoveAndSlide();
                _isAttacking = false;
            }
            else
            {
                Velocity = Vector3.Zero;
                MoveAndSlide();
                _isAttacking = true;

                _attackTimer -= (float)delta;
                if (_attackTimer <= 0f)
                {
                    PerformAttack();
                    _attackTimer = AttackCooldown;
                }
            }
        }

        // Real player damage through the unified entry point: mitigated by
        // armor/buffs/DNA inside PlayerController, parryable when the
        // attacker resolves as an EnemyController (bosses do not, so this
        // melee is NOT parryable — same contract as Prime's laser/area).
        // _player is cached in _Ready (no per-frame group search).
        private void PerformAttack()
        {
            if (_player is PlayerController player && !player.IsDead &&
                !player.IsTeardownStarted)
            {
                player.ApplyDamageFrom(Damage, this, CombatDamageTypes.Physical);
            }
            GD.Print($"[BringerOfChaos] ¡Ataque METALFLESH! Daño: {Damage}");
        }

        public void ApplyDamage(float amount)
        {
            if (!float.IsFinite(amount) || amount < 0.0f)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (_isDefeated || amount == 0.0f)
                return;

            CurrentHealth = Mathf.Max(0.0f, CurrentHealth - amount);
            if (CurrentHealth <= 0.0f)
                AwardDefeatRewardAsync();
        }

        private async void AwardDefeatRewardAsync()
        {
            if (_isDefeated)
                return;

            _isDefeated = true;
            await LootRewardManager.Instance.OnBossDefeated("BringerOfChaos", 300);
            QueueFree();
        }
    }
}