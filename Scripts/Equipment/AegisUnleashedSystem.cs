using System;
using Godot;
using ConquerOfDarkness.Core;

namespace ConquerOfDarkness.Equipment;

public enum AegisUnleashedMode
{
    Mechanical,
    MetalAndFlesh
}

[GlobalClass]
public partial class AegisUnleashedSystem : Node
{
    [Signal]
    public delegate void StateChangedEventHandler(int mode, bool active, float remainingSeconds);

    [Export(PropertyHint.Range, "1.0,60.0,1.0")]
    public float DurationSeconds { get; set; } = 15.0f;

    [Export(PropertyHint.Range, "1.0,180.0,1.0")]
    public float CooldownSeconds { get; set; } = 45.0f;

    [Export(PropertyHint.Range, "0.0,100.0,1.0")]
    public float ActivationEnergyCost { get; set; } = 20.0f;

    public AegisUnleashedMode SelectedMode { get; private set; } = AegisUnleashedMode.Mechanical;
    public AegisUnleashedMode? ActiveMode { get; private set; }
    public float ActiveTimeRemaining { get; private set; }
    public float CooldownRemaining { get; private set; }
    public bool IsActive => ActiveMode.HasValue;
    public bool IsReady => !IsActive && CooldownRemaining <= 0.0f;

    public float IncomingDamageMultiplier => ActiveMode switch
    {
        AegisUnleashedMode.Mechanical => 0.8f,
        AegisUnleashedMode.MetalAndFlesh => 1.1f,
        _ => 1.0f
    };

    public float MovementMultiplier => ActiveMode switch
    {
        AegisUnleashedMode.Mechanical => 0.9f,
        AegisUnleashedMode.MetalAndFlesh => 1.1f,
        _ => 1.0f
    };

    public override void _Ready()
    {
        ValidateConfiguration();
    }

    public override void _Process(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0.0)
            throw new ArgumentOutOfRangeException(nameof(delta), "Unleashed delta must be finite and non-negative.");

        float elapsed = (float)delta;
        if (ActiveMode.HasValue)
        {
            ActiveTimeRemaining = Mathf.Max(0.0f, ActiveTimeRemaining - elapsed);
            if (ActiveTimeRemaining <= 0.0f)
                EndActivation();
            else
                EmitSignal(SignalName.StateChanged, (int)ActiveMode.Value, true, ActiveTimeRemaining);
            return;
        }

        CooldownRemaining = Mathf.Max(0.0f, CooldownRemaining - elapsed);
    }

    public bool TrySelectMode(AegisUnleashedMode mode)
    {
        if (!Enum.IsDefined(mode) || IsActive || CooldownRemaining > 0.0f)
            return false;

        SelectedMode = mode;
        return true;
    }

    public bool TryActivate(AegisUnleashedMode mode, bool inCombat)
    {
        if (!inCombat || !Enum.IsDefined(mode) || !IsReady || !HasAuthority())
            return false;

        SelectedMode = mode;
        ActiveMode = mode;
        ActiveTimeRemaining = DurationSeconds;
        EmitSignal(SignalName.StateChanged, (int)mode, true, ActiveTimeRemaining);
        EventBus.Instance.EmitGambitExecuted($"UnleashedActivated_{mode}");
        return true;
    }

    public bool Cancel()
    {
        if (!ActiveMode.HasValue || !HasAuthority())
            return false;

        EndActivation();
        return true;
    }

    private void EndActivation()
    {
        AegisUnleashedMode mode = ActiveMode ?? SelectedMode;
        ActiveMode = null;
        ActiveTimeRemaining = 0.0f;
        CooldownRemaining = CooldownSeconds;
        EmitSignal(SignalName.StateChanged, (int)mode, false, 0.0f);
    }

    private void ValidateConfiguration()
    {
        if (!float.IsFinite(DurationSeconds) || DurationSeconds <= 0.0f ||
            !float.IsFinite(CooldownSeconds) || CooldownSeconds <= 0.0f ||
            !float.IsFinite(ActivationEnergyCost) || ActivationEnergyCost < 0.0f)
        {
            throw new InvalidOperationException("A.E.G.I.S. Unleashed settings are invalid.");
        }
    }

    private static bool HasAuthority()
    {
        P2PNetworkManager? network = P2PNetworkManager.Instance;
        return network?.IsNetworkActive != true || network.IsHost;
    }
}
