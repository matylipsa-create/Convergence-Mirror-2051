using Godot;
using System;
using ConquerOfDarkness.Core;

namespace ConquerOfDarkness.Bosses;

[GlobalClass]
public partial class OmniosFinalBossController : CharacterBody3D
{
    public enum Act
    {
        One = 1,
        Two = 2,
        Three = 3,
        Four = 4
    }

    [Export]
    public float MaxHealth { get; private set; } = 20000.0f;

    [Export]
    public Act StartingAct { get; private set; } = Act.One;

    public Act CurrentAct { get; private set; } = Act.One;
    public float CurrentHealth { get; private set; }
    public bool IsDefeated { get; private set; }
    public float HealthPercentage => MaxHealth > 0.0f ? CurrentHealth / MaxHealth : 0.0f;

    public event Action<Act>? ActChanged;

    private static readonly string[] ActNames = { "One", "Two", "Three", "Four" };

    public override void _Ready()
    {
        if (!float.IsFinite(MaxHealth) || MaxHealth <= 0.0f ||
            !Enum.IsDefined(StartingAct))
        {
            throw new InvalidOperationException("Ommnios configuration is invalid.");
        }

        CurrentHealth = MaxHealth;
        CurrentAct = StartingAct;
        EmitStat("OmniosHealth", CurrentHealth);
        ActChanged?.Invoke(CurrentAct);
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
        EmitStat("OmniosHealth", CurrentHealth);
        AdvanceActsForCurrentHealth();
        if (CurrentHealth == 0.0f)
        {
            IsDefeated = true;
            EmitGambit("OmniosDefeated");
        }
    }

    public bool AdvanceAct()
    {
        if (CurrentAct == Act.Four || IsDefeated)
        {
            return false;
        }

        CurrentAct = (Act)((int)CurrentAct + 1);
        ActChanged?.Invoke(CurrentAct);
        EmitGambit($"OmniosAct{ActNames[(int)CurrentAct - 1]}");
        if (CurrentAct == Act.Four)
        {
            EmitGambit("OmniosInsideTheCore");
        }

        return true;
    }

    private void AdvanceActsForCurrentHealth()
    {
        while ((int)CurrentAct < (int)Act.Four)
        {
            float threshold = CurrentAct switch
            {
                Act.One => 0.75f,
                Act.Two => 0.50f,
                Act.Three => 0.25f,
                _ => 0.0f
            };

            if (HealthPercentage > threshold)
            {
                break;
            }

            AdvanceAct();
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
            GD.PushError("[OmniosFinalBossController] EventBus is unavailable.");
            return null;
        }
    }
}
