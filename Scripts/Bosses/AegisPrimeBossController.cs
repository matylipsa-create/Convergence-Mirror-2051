using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Convergence.Core;
using Convergence.Progression;
using ConquerOfDarkness;

namespace Convergence.Bosses
{
    public partial class AegisPrimeBossController : CharacterBody3D, IDamageReceiver
    {
        [Export] public float MaxHealth = 15000.0f;
        [Export] public float Phase2Threshold = 0.66f; // 66%
        [Export] public float Phase3Threshold = 0.33f; // 33%

        [Export] public float BaseAttackCooldown = 2.0f;
        [Export] public float Phase3AttackCooldown = 0.8f;
        [Export] public float Phase1BurstCount = 3.0f;
        [Export] public float Phase1BurstDamage = 350.0f;
        [Export] public float Phase2LaserDamage = 500.0f;
        [Export] public float Phase2LaserRange = 40.0f;
        [Export] public float Phase3AreaDamage = 900.0f;
        [Export] public float Phase3AreaRadius = 12.0f;

        private float _currentHealth;
        private int _currentPhase = 1;
        private Node3D? _player;

        // Observable contract (same shape as Omnios/TrueReversor):
        // C# event + Godot signal for HUD/tests, no per-frame allocation.
        // Godot signal `PhaseChanged` (delegate below) only — a C# event
        // with the same name collides with the generated SignalName
        // accessor (CS0102). Subscribers use += on the signal delegate.
        [Signal]
        public delegate void PhaseChangedEventHandler(int phase);
        [Signal]
        public delegate void DefeatedEventHandler();

        public float CurrentHealth => _currentHealth;
        public int CurrentPhase => _currentPhase;
        public bool IsDefeated => _isDefeated;
        public bool HasSummonedBringer => _hasSummoned;
        public float HealthPercentage => MaxHealth > 0.0f ? _currentHealth / MaxHealth : 0.0f;

        private float _attackTimer = 0f;
        private float _attackCooldown = 2.0f;

        // Para invocar al Bringer of Chaos
        [Export] public Godot.PackedScene? BringerOfChaosScene;
        [Export] public Godot.PackedScene? ProjectileScene;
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
            float healthPercent = HealthPercentage;

            // Evaluate BOTH thresholds every tick: a single massive hit can
            // jump phase 1 -> 3, and the phase-2 summon must not be skipped.
            if (healthPercent <= Phase2Threshold && _currentPhase < 2)
            {
                _currentPhase = 2;
                GD.Print("[AegisPrime] FASE 2: Invocando al Bringer of Chaos.");
                SummonBringerOfChaos();
                EmitSignal(SignalName.PhaseChanged, 2);
            }
            if (healthPercent <= Phase3Threshold && _currentPhase < 3)
            {
                _currentPhase = 3;
                GD.Print("[AegisPrime] FASE 3: Modo Berserk. Ataques de área activados.");
                _attackCooldown = Phase3AttackCooldown;
                EmitSignal(SignalName.PhaseChanged, 3);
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
            _attackCooldown = _currentPhase >= 3 ? Phase3AttackCooldown : BaseAttackCooldown;

            switch (_currentPhase)
            {
                case 1:
                    PerformBurst();
                    break;
                case 2:
                    PerformLaserPulse();
                    break;
                case 3:
                    PerformAreaBurst();
                    break;
            }
        }

        private void PerformBurst()
        {
            if (ProjectileScene is null)
            {
                GD.PushWarning("[AegisPrime] Fase 1: escena de proyectiles no asignada.");
                return;
            }

            if (_player is not PlayerController player)
                return;

            int volleys = Mathf.CeilToInt(Phase1BurstCount);
            if (volleys < 1)
                volleys = 1;
            Vector3 baseDirection = _player.GlobalPosition - GlobalPosition;
            if (baseDirection.LengthSquared() <= 0.000001f)
                return;
            baseDirection = baseDirection.Normalized();

            for (int index = 0; index < volleys; index++)
            {
                Node3D projectile = ProjectileScene.Instantiate<Node3D>();
                GetTree().Root.AddChild(projectile);
                Vector3 spread = new Vector3(
                    (float)(index - (volleys - 1) * 0.5f) * 2.0f,
                    0.0f,
                    0.0f);
                projectile.GlobalPosition = GlobalPosition + baseDirection * 2.0f + spread;

                if (projectile is ProjectileController controller)
                {
                    controller.Speed = 90.0f;
                    controller.Damage = Phase1BurstDamage;
                    controller.Launch(baseDirection);
                }
            }

            GD.Print($"[AegisPrime] Fase 1: Ráfaga de metralla x{volleys} (daño {Phase1BurstDamage}).");
        }

        private void PerformLaserPulse()
        {
            if (_player is not PlayerController player)
                return;

            if (player.GlobalPosition.DistanceSquaredTo(GlobalPosition) > Phase2LaserRange * Phase2LaserRange)
                return;

            player.ApplyDamageFrom(Phase2LaserDamage, this, CombatDamageTypes.Quantum);
            player.ApplyHordeKnockback(new Vector3(0.0f, 2.0f, 0.0f));
            GD.Print($"[AegisPrime] Fase 2: Pulso láser aplicado (daño {Phase2LaserDamage}).");
        }

        private void PerformAreaBurst()
        {
            // Radius gate: the exported Phase3AreaRadius was decorative.
            // Group lookup happens only on attack cadence (not per frame).
            float radiusSquared = Phase3AreaRadius * Phase3AreaRadius;
            Godot.Collections.Array<Node> players = GetTree().GetNodesInGroup("Player");
            foreach (Node node in players)
            {
                if (node is PlayerController player &&
                    !player.IsDead && !player.IsTeardownStarted &&
                    GlobalPosition.DistanceSquaredTo(player.GlobalPosition) <= radiusSquared)
                {
                    player.ApplyDamageFrom(Phase3AreaDamage, this, CombatDamageTypes.Physical);
                }
            }

            GD.Print($"[AegisPrime] Fase 3: ¡DAÑO MASIVO DE ÁREA! (daño {Phase3AreaDamage} en radio {Phase3AreaRadius}).");
        }

        private void SummonBringerOfChaos()
        {
            // Single-summon guard only: retries stay possible when the scene
            // is unassigned (export wired later) instead of latching forever.
            if (_hasSummoned || BringerOfChaosScene == null) return;

            _hasSummoned = true;
            Node3D chaos = BringerOfChaosScene.Instantiate<Node3D>();
            GetTree().Root.AddChild(chaos);
            chaos.GlobalPosition = GlobalPosition + new Vector3(0, 0, 5);
            GD.Print("[AegisPrime] Bringer of Chaos desplegado.");
        }

        // Unified damage contract (same shape as Omnios.ApplyDamage):
        // finite validation, zero no-op, clamped at 0, phase evaluation is
        // immediate so big hits crossing thresholds transition at once.
        public void ApplyDamage(float amount)
        {
            if (!float.IsFinite(amount) || amount < 0.0f)
                throw new ArgumentOutOfRangeException(nameof(amount));
            if (_isDefeated || amount == 0.0f)
                return;

            _currentHealth = Mathf.Max(0.0f, _currentHealth - amount);
            if (_currentHealth <= 0.0f)
            {
                Die();
                return;
            }
            UpdatePhase();
        }

        public void TakeDamage(float amount) => ApplyDamage(amount);

        // Prime reward: the defeated boss's core. There is no Prime form on
        // AegisController yet (forms/piloting are separate systems), so the
        // tangible grant is the boss_core loot deposit from OnBossDefeated
        // plus the GreyCore path unlock below — inventing a Prime form here
        // would fork the symbiosis contract. Signal fires for HUD/tests.
        private async void Die()
        {
            if (_isDefeated)
                return;

            _isDefeated = true;
            GD.Print("[AegisPrime] Derrotado. Has obtenido el Núcleo Prime.");
            EmitSignal(SignalName.Defeated);
            await LootRewardManager.Instance.OnBossDefeated("AegisPrime", 1000);

            PathSystem? pathSystem = AIOrchestrator.Instance?.PathProgression;
            if (pathSystem is not null)
            {
                pathSystem.EquipCore(CoreType.GreyCore);
                GD.Print("[AegisPrime] Senda Gris desbloqueada: Núcleo GreyCore equipado al Portador.");
            }

            QueueFree();
        }
    }
}
