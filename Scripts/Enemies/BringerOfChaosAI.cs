using Godot;
using Convergence.Core;

namespace Convergence.Enemies
{
    public partial class BringerOfChaosAI : CharacterBody3D
    {
        [Export] public float Speed = 6.0f;
        [Export] public float AttackRange = 2.5f;
        [Export] public float Damage = 25.0f;
        [Export] public float AttackCooldown = 1.5f;

        private Node3D? _player;
        private float _attackTimer = 0f;
        private bool _isAttacking = false;

        public override void _Ready()
        {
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

        private void PerformAttack()
        {
            GD.Print($"[BringerOfChaos] ¡Ataque METALFLESH! Daño: {Damage}");
            // TODO: Aquí se conectará con el sistema de daño del jugador
            // Ejemplo: _player.TakeDamage(Damage);
        }
    }
}