using Godot;
using System;
using ConquerOfDarkness.Core;

namespace ConquerOfDarkness.Bosses;

public enum ReversorAttackKind
{
    CqcStrike,
    DestructiveGrab
}

[GlobalClass]
public partial class TrueReversorMirrorController : CharacterBody3D
{
    [Export]
    public float MaxHealth { get; private set; } = 5000.0f;

    [Export(PropertyHint.Range, "0.01,0.99,0.01")]
    public float PhaseTransitionThreshold { get; private set; } = 0.25f;

    [Export]
    public float CqcAttackIntervalEnraged { get; private set; } = 0.8f;

    [Export(PropertyHint.Range, "1,20,1")]
    public int AttacksBetweenGrabs { get; set; } = 4;

    [Export]
    public float CqcAttackDamage { get; private set; } = 120.0f;

    [Export]
    public float DestructiveGrabDamage { get; private set; } = 300.0f;

    public float CurrentHealth { get; private set; }
    public bool IsEnraged { get; private set; }
    public bool IsDefeated { get; private set; }
    public float HealthPercentage => MaxHealth > 0.0f ? CurrentHealth / MaxHealth : 0.0f;

    public event Action<ReversorAttackKind, float>? AttackRequested;

    private float _attackTimer;
    private int _attacksSinceGrab;

    public override void _Ready()
    {
        ValidateConfiguration();
        CurrentHealth = MaxHealth;
        EmitStat("ReversorHealth", CurrentHealth);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (IsDefeated || !IsEnraged || !double.IsFinite(delta) || delta <= 0.0)
        {
            return;
        }

        _attackTimer += (float)delta;
        if (_attackTimer < CqcAttackIntervalEnraged)
        {
            return;
        }

        _attackTimer = 0.0f;
        bool destructiveGrab = ++_attacksSinceGrab >= AttacksBetweenGrabs;
        if (destructiveGrab)
        {
            _attacksSinceGrab = 0;
        }

        ReversorAttackKind kind = destructiveGrab
            ? ReversorAttackKind.DestructiveGrab
            : ReversorAttackKind.CqcStrike;
        float damage = destructiveGrab ? DestructiveGrabDamage : CqcAttackDamage;
        AttackRequested?.Invoke(kind, damage);
        EmitGambit(destructiveGrab ? "ReversorDestructiveGrab" : "ReversorCqcAttack");
    }

    public void TakeDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
        }

        if (IsDefeated || amount == 0.0f)
        {
            return;
        }

        CurrentHealth = Mathf.Max(0.0f, CurrentHealth - amount);
        EmitStat("ReversorHealth", CurrentHealth);
        if (!IsEnraged && HealthPercentage <= PhaseTransitionThreshold)
        {
            IsEnraged = true;
            EmitGambit("ReversorFinalPhase");
        }

        if (CurrentHealth == 0.0f)
        {
            IsDefeated = true;
            EmitGambit("ReversorDefeated");
        }
    }

    private void ValidateConfiguration()
    {
        if (!float.IsFinite(MaxHealth) || MaxHealth <= 0.0f ||
            !float.IsFinite(PhaseTransitionThreshold) ||
            PhaseTransitionThreshold <= 0.0f || PhaseTransitionThreshold >= 1.0f ||
            !float.IsFinite(CqcAttackIntervalEnraged) || CqcAttackIntervalEnraged <= 0.0f ||
            AttacksBetweenGrabs <= 0 ||
            !float.IsFinite(CqcAttackDamage) || CqcAttackDamage < 0.0f ||
            !float.IsFinite(DestructiveGrabDamage) || DestructiveGrabDamage < 0.0f)
        {
            throw new InvalidOperationException("True Reversor configuration contains invalid values.");
        }
    }

    private static void EmitGambit(string name)
    {
        TryGetEventBus()?.EmitGambitExecuted(name);
    }

    private static void EmitStat(string name, float value)
    {
        TryGetEventBus()?.EmitStatChanged(name, value);
    }

    private static EventBus? TryGetEventBus()
    {
        try
        {
            EventBus eventBus = EventBus.Instance;
            return GodotObject.IsInstanceValid(eventBus) ? eventBus : null;
        }
        catch (InvalidOperationException)
        {
            GD.PushError("[TrueReversorMirrorController] EventBus is unavailable.");
            return null;
        }
    }
}
