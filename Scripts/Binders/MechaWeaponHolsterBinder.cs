using System;
using Convergence.Core;
using Godot;
using Sinerys.Combat;

namespace Convergence.Binders;

public enum MechaWeaponHolsterState
{
    Holstered,
    Deploying,
    Equipped,
    Stowing
}

public partial class MechaWeaponHolsterBinder : Node, ISynapseAgent
{
    [Export]
    public NodePath WeaponVisualPath { get; set; } = new("../HolsterWeapon");

    [Export(PropertyHint.Range, "0.05,5.0,0.05")]
    public float DeploySeconds { get; set; } = 0.35f;

    [Export(PropertyHint.Range, "0.05,5.0,0.05")]
    public float StowSeconds { get; set; } = 0.25f;

    [Signal]
    public delegate void StateChangedEventHandler(int state);

    private readonly Vector3 _holsteredScale = Vector3.One * 0.7f;
    private readonly Vector3 _equippedScale = Vector3.One;
    private readonly Vector3 _holsteredPosition = new(0.58f, -0.42f, 0.48f);
    private readonly Vector3 _equippedPosition = new(0.58f, -0.20f, -0.76f);

    private Node3D? _weaponVisual;
    private AegisController? _aegis;
    private float _transitionRemaining;
    private bool _registered;
    private bool _aegisEventsSubscribed;

    public string AgentName => "Mecha_Weapon_Holster_Binder";
    public AgentBias Bias => AgentBias.Gameplay;
    public bool IsActive { get; set; } = true;
    public MechaWeaponHolsterState CurrentState { get; private set; } = MechaWeaponHolsterState.Holstered;

    public override void _Ready()
    {
        if (!float.IsFinite(DeploySeconds) || DeploySeconds <= 0.0f ||
            !float.IsFinite(StowSeconds) || StowSeconds <= 0.0f)
        {
            throw new InvalidOperationException("Holster transition durations must be finite and positive.");
        }

        _weaponVisual = GetNodeOrNull<Node3D>(WeaponVisualPath)
            ?? throw new InvalidOperationException(
                $"Mecha weapon holster path '{WeaponVisualPath}' is invalid.");
        _aegis = GetParent() as AegisController;
        if (_aegis is not null && !_aegisEventsSubscribed)
        {
            _aegis.PilotFusionChanged += OnPilotFusionChanged;
            _aegis.PilotEjected += OnPilotEjected;
            _aegisEventsSubscribed = true;
        }

        ApplyHolsteredPose();
        AIOrchestrator? orchestrator = AIOrchestrator.Instance;
        if (orchestrator is null)
            throw new InvalidOperationException("Mecha weapon holster requires the AIOrchestrator autoload.");
        orchestrator.RegisterAgent(this);
    }

    public override void _ExitTree()
    {
        if (_aegis is not null && _aegisEventsSubscribed)
        {
            _aegis.PilotFusionChanged -= OnPilotFusionChanged;
            _aegis.PilotEjected -= OnPilotEjected;
        }
        _aegisEventsSubscribed = false;
        _aegis = null;

        if (_registered)
            AIOrchestrator.Instance?.UnregisterAgent(this);
        _registered = false;
        _weaponVisual = null;
    }

    public void InitializeSynapse()
    {
        _registered = true;
        IsActive = true;
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        if (!IsActive)
            return;

        float dt = Mathf.Max(0.0f, (float)delta);
        Node3D? visual = _weaponVisual;
        if (visual is null || !GodotObject.IsInstanceValid(visual))
            return;

        if (CurrentState == MechaWeaponHolsterState.Deploying)
        {
            float duration = DeploySeconds;
            float remaining = Mathf.Max(0.0f, _transitionRemaining - dt);
            float progress = duration <= 0.0f
                ? 1.0f
                : Mathf.Clamp(1.0f - (remaining / duration), 0.0f, 1.0f);
            ApplyPose(visual, progress);
            _transitionRemaining = remaining;

            if (remaining <= 0.0f)
                ChangeState(MechaWeaponHolsterState.Equipped);
        }
        else if (CurrentState == MechaWeaponHolsterState.Stowing)
        {
            float duration = StowSeconds;
            float remaining = Mathf.Max(0.0f, _transitionRemaining - dt);
            float progress = duration <= 0.0f
                ? 0.0f
                : Mathf.Clamp(remaining / duration, 0.0f, 1.0f);
            ApplyPose(visual, progress);
            _transitionRemaining = remaining;

            if (remaining <= 0.0f)
                ChangeState(MechaWeaponHolsterState.Holstered);
        }
    }

    public void ShutdownSynapse()
    {
        if (_registered)
            _registered = false;
        IsActive = false;
        _transitionRemaining = 0.0f;
        CurrentState = MechaWeaponHolsterState.Holstered;
        ApplyHolsteredPose();
    }

    public bool RequestDeploy()
    {
        if (CurrentState != MechaWeaponHolsterState.Holstered)
            return false;

        ChangeState(MechaWeaponHolsterState.Deploying);
        _transitionRemaining = DeploySeconds;
        Node3D? visual = _weaponVisual;
        if (visual is not null)
            visual.Visible = true;
        return true;
    }

    public bool RequestStow()
    {
        if (CurrentState != MechaWeaponHolsterState.Equipped)
            return false;

        ChangeState(MechaWeaponHolsterState.Stowing);
        _transitionRemaining = StowSeconds;
        return true;
    }

    public bool CancelDeployment()
    {
        if (CurrentState != MechaWeaponHolsterState.Deploying)
            return false;

        _transitionRemaining = 0.0f;
        ChangeState(MechaWeaponHolsterState.Holstered);
        ApplyHolsteredPose();
        return true;
    }

    private void OnPilotFusionChanged(bool isPiloted)
    {
        if (isPiloted)
            RequestDeploy();
        else if (!RequestStow())
            CancelDeployment();
    }

    private void OnPilotEjected()
    {
        if (!RequestStow())
            CancelDeployment();
    }

    private void ChangeState(MechaWeaponHolsterState nextState)
    {
        if (nextState == CurrentState)
            return;

        CurrentState = nextState;
        if (nextState == MechaWeaponHolsterState.Equipped)
            ApplyEquippedPose();
        else if (nextState == MechaWeaponHolsterState.Holstered)
            ApplyHolsteredPose();

        EmitSignal(SignalName.StateChanged, (int)nextState);
        GD.Print($"[MechaWeaponHolster] State: {nextState}");
    }

    private void ApplyHolsteredPose()
    {
        Node3D? visual = _weaponVisual;
        if (visual is null)
            return;

        visual.Position = _holsteredPosition;
        visual.Rotation = new Vector3(0.0f, Mathf.Pi * 0.5f, -0.18f);
        visual.Scale = _holsteredScale;
        visual.Visible = false;
    }

    private void ApplyEquippedPose()
    {
        Node3D? visual = _weaponVisual;
        if (visual is null)
            return;

        visual.Position = _equippedPosition;
        visual.Rotation = Vector3.Zero;
        visual.Scale = _equippedScale;
        visual.Visible = true;
    }

    private void ApplyPose(Node3D visual, float equippedProgress)
    {
        float smooth = equippedProgress * equippedProgress * (3.0f - 2.0f * equippedProgress);
        visual.Position = _holsteredPosition.Lerp(_equippedPosition, smooth);
        visual.Scale = _holsteredScale.Lerp(_equippedScale, smooth);
        visual.Rotation = new Vector3(
            0.0f,
            Mathf.Lerp(Mathf.Pi * 0.5f, 0.0f, smooth),
            Mathf.Lerp(-0.18f, 0.0f, smooth));
        visual.Visible = true;
    }
}
