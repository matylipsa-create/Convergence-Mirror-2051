using Godot;
using System.Collections.Generic;
using System;
using System.Threading.Tasks;
using Convergence.Core;

namespace Convergence.Bosses
{
    public partial class AegisPrimeBossController : CharacterBody3D
    {
        [Export] public float MaxHealth = 15000.0f;
        [Export] public float Phase2Threshold = 0.66f; // 66%
        [Export] public float Phase3Threshold = 0.33f; // 33%

        private float _currentHealth;
        private int _currentPhase = 1;
        private Node3D? _player;

        private float _attackTimer = 0f;
        private float _attackCooldown = 2.0f;

        // Para invocar al Bringer of Chaos
        [Export] public Godot.PackedScene? BringerOfChaosScene;
        private bool _hasSummoned = false;
        private bool _isDefeated;

        public override void _Ready()
        {
            _currentHealth = MaxHealth;
            _player = GetTree().GetFirstNodeInGroup("Player") as Node3D;
            GD.Print($"[AegisPrime] Jefe iniciado. HP: {MaxHealth}");
        }

        public override void _PhysicsProcess(double delta)
        {
            if (_player == null || !IsInstanceValid(_player)) return;

            UpdatePhase();
            HandleAttacks((float)delta);
        }

        private void UpdatePhase()
        {
            float healthPercent = _currentHealth / MaxHealth;

            if (healthPercent <= Phase3Threshold && _currentPhase < 3)
            {
                _currentPhase = 3;
                GD.Print("[AegisPrime] FASE 3: Modo Berserk. Ataques de área activados.");
                // Aumentar la velocidad de ataque
                _attackCooldown = 0.8f;
            }
            else if (healthPercent <= Phase2Threshold && _currentPhase < 2)
            {
                _currentPhase = 2;
                GD.Print("[AegisPrime] FASE 2: Invocando al Bringer of Chaos.");
                SummonBringerOfChaos();
            }
        }

        private void HandleAttacks(float delta)
        {
            _attackTimer -= delta;
            if (_attackTimer <= 0f)
            {
                PerformAttack();
                _attackTimer = _attackCooldown;
            }
        }

        private void PerformAttack()
        {
            if (_currentPhase == 1)
            {
                GD.Print("[AegisPrime] Fase 1: Ráfaga de metralla.");
                // TODO: Instanciar proyectil y aplicar daño
            }
            else if (_currentPhase == 2)
            {
                GD.Print("[AegisPrime] Fase 2: Ataque de pulso láser.");
                // TODO: Lógica de ataque a distancia
            }
            else if (_currentPhase == 3)
            {
                GD.Print("[AegisPrime] Fase 3: ¡DAÑO MASIVO DE ÁREA!");
                // TODO: Aplicar daño en un radio (Area3D)
            }
        }

        private void SummonBringerOfChaos()
        {
            if (_hasSummoned || BringerOfChaosScene == null) return;

            _hasSummoned = true;
            var chaos = BringerOfChaosScene.Instantiate<Node3D>();
            GetTree().Root.AddChild(chaos);
            chaos.GlobalPosition = GlobalPosition + new Vector3(0, 0, 5);
            GD.Print("[AegisPrime] Bringer of Chaos desplegado.");
        }

        public void TakeDamage(float amount)
        {
            if (!float.IsFinite(amount) || amount < 0.0f)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (_isDefeated || amount == 0.0f)
                return;

            _currentHealth -= amount;
            if (_currentHealth <= 0)
            {
                Die();
            }
        }

        private async void Die()
        {
            if (_isDefeated)
                return;

            _isDefeated = true;
            GD.Print("[AegisPrime] Derrotado. Has obtenido el Núcleo Prime.");
            await LootRewardManager.Instance.OnBossDefeated("AegisPrime", 1000);
            // TODO: Otorgar la fase Prime al Aegis del jugador
            QueueFree();
        }
    }
}