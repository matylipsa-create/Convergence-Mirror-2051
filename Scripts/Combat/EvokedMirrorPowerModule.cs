using Godot;
using System;
using ConquerOfDarkness.Core;

namespace ConquerOfDarkness.Combat;

[GlobalClass]
public partial class EvokedMirrorPowerModule : Node
{
    [Export]
    public float MaxHatred { get; private set; } = 100.0f;

    [Export]
    public float HatredCostPerSecond { get; private set; } = 10.0f;

    [Export]
    public float HatredRegenPerSecond { get; private set; } = 2.0f;

    [Export]
    public float DamageMultiplier { get; private set; } = 3.0f;

    public float CurrentHatred { get; private set; }
    public bool IsActive { get; private set; }
    public float CurrentDamageMultiplier => IsActive ? DamageMultiplier : 1.0f;

    public override void _Ready()
    {
        if (!float.IsFinite(MaxHatred) || MaxHatred <= 0.0f ||
            !float.IsFinite(HatredCostPerSecond) || HatredCostPerSecond < 0.0f ||
            !float.IsFinite(HatredRegenPerSecond) || HatredRegenPerSecond < 0.0f ||
            !float.IsFinite(DamageMultiplier) || DamageMultiplier < 1.0f)
        {
            throw new InvalidOperationException("Evoked Mirror power configuration is invalid.");
        }

        CurrentHatred = MaxHatred;
        EmitHatred();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!double.IsFinite(delta) || delta <= 0.0)
        {
            return;
        }

        float elapsed = (float)delta;
        if (IsActive)
        {
            CurrentHatred = Mathf.Max(0.0f, CurrentHatred - HatredCostPerSecond * elapsed);
            EmitHatred();
            if (CurrentHatred <= 0.0f)
            {
                Deactivate();
            }

            return;
        }

        CurrentHatred = Mathf.Min(MaxHatred, CurrentHatred + HatredRegenPerSecond * elapsed);
        EmitHatred();
    }

    public bool Activate()
    {
        if (IsActive || CurrentHatred <= 0.0f)
        {
            return false;
        }

        IsActive = true;
        EmitGambit("EvokedMirrorActivate");
        return true;
    }

    public void Deactivate()
    {
        if (!IsActive)
        {
            return;
        }

        IsActive = false;
        EmitGambit("EvokedMirrorDeactivate");
    }

    private void EmitHatred()
    {
        TryGetEventBus()?.EmitStatChanged("Hatred", CurrentHatred);
    }

    private static void EmitGambit(string name)
    {
        TryGetEventBus()?.EmitGambitExecuted(name);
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
            GD.PushError("[EvokedMirrorPowerModule] EventBus is unavailable.");
            return null;
        }
    }
}
