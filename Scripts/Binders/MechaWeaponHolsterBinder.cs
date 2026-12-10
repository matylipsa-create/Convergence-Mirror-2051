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

public enum MechaCombatPhase
{
    Omni,
    Unleashed
}

public enum MechaWeaponBranch
{
    C,
    D,
    F
}

public enum MechaWeaponSocket
{
    Back,
    Hands,
    Shoulders
}

public readonly record struct MechaWeaponDecisionInput(
    bool IsUnleashed,
    bool IsPiloted,
    bool ThreatDetected,
    bool HandsAvailable,
    bool ShouldersAvailable);

public readonly record struct MechaWeaponDecision(
    MechaWeaponBranch Branch,
    int A,
    int B,
    float SupportRatio,
    string AppliedRule);

public partial class MechaWeaponHolsterBinder : Node, ISynapseAgent
{
    public const float MinimumSupportRatio = 0.60f;
    private const float ThreatTensionThreshold = 0.60f;

    [Export]
    public NodePath WeaponVisualPath { get; set; } = new("../HolsterWeapon");

    [Export]
    public NodePath BackSocketPath { get; set; } = new("../WeaponSockets/Back");

    [Export]
    public NodePath HandsSocketPath { get; set; } = new("../WeaponSockets/Hands");

    [Export]
    public NodePath ShouldersSocketPath { get; set; } = new("../WeaponSockets/Shoulders");

    [Export]
    public NodePath PoseRootPath { get; set; } = new("../VisualRoot");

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
    private Node3D? _backSocket;
    private Node3D? _handsSocket;
    private Node3D? _shouldersSocket;
    private Node3D? _poseRoot;
    private AegisController? _aegis;
    private Vector3 _omniPosePosition;
    private Vector3 _omniPoseRotation;
    private Vector3 _omniPoseScale;
    private float _transitionRemaining;
    private Vector3 _transitionStartPosition;
    private Vector3 _transitionStartRotation;
    private Vector3 _transitionStartScale;
    private Vector3 _transitionTargetPosition;
    private Vector3 _transitionTargetRotation;
    private Vector3 _transitionTargetScale;
    private bool _lastPilotedState;
    private bool _lastThreatDetected;
    private bool _registered;
    private bool _aegisEventsSubscribed;

    public string AgentName => "Mecha_Weapon_Holster_Binder";
    public AgentBias Bias => AgentBias.Gameplay;
    public bool IsActive { get; set; } = true;
    public MechaWeaponHolsterState CurrentState { get; private set; } = MechaWeaponHolsterState.Holstered;
    public MechaCombatPhase CurrentPhase { get; private set; } = MechaCombatPhase.Omni;
    public MechaWeaponBranch CurrentBranch { get; private set; } = MechaWeaponBranch.F;
    public MechaWeaponSocket CurrentSocket { get; private set; } = MechaWeaponSocket.Back;
    public MechaWeaponDecision LastDecision { get; private set; }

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
        _backSocket = GetNodeOrNull<Node3D>(BackSocketPath)
            ?? throw new InvalidOperationException($"Back weapon socket path '{BackSocketPath}' is invalid.");
        _handsSocket = GetNodeOrNull<Node3D>(HandsSocketPath)
            ?? throw new InvalidOperationException($"Hands weapon socket path '{HandsSocketPath}' is invalid.");
        _shouldersSocket = GetNodeOrNull<Node3D>(ShouldersSocketPath)
            ?? throw new InvalidOperationException(
                $"Shoulders weapon socket path '{ShouldersSocketPath}' is invalid.");
        _poseRoot = GetNodeOrNull<Node3D>(PoseRootPath)
            ?? throw new InvalidOperationException($"Mecha pose root path '{PoseRootPath}' is invalid.");
        _omniPosePosition = _poseRoot.Position;
        _omniPoseRotation = _poseRoot.Rotation;
        _omniPoseScale = _poseRoot.Scale;
        _aegis = GetParent() as AegisController;
        if (_aegis is not null && !_aegisEventsSubscribed)
        {
            _aegis.PilotFusionChanged += OnPilotFusionChanged;
            _aegis.PilotEjected += OnPilotEjected;
            _aegis.RampageStarted += OnRampageStarted;
            _aegis.RampageEnded += OnRampageEnded;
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
            _aegis.RampageStarted -= OnRampageStarted;
            _aegis.RampageEnded -= OnRampageEnded;
        }
        _aegisEventsSubscribed = false;
        _aegis = null;

        if (_registered)
            AIOrchestrator.Instance?.UnregisterAgent(this);
        _registered = false;
        _weaponVisual = null;
        _backSocket = null;
        _handsSocket = null;
        _shouldersSocket = null;
        _poseRoot = null;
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

        bool isPiloted = _aegis?.IsPiloted == true;
        bool threatDetected = telemetry.CurrentTensionLevel >= ThreatTensionThreshold ||
            _aegis?.IsRampage == true;
        if (_lastPilotedState != isPiloted || _lastThreatDetected != threatDetected)
        {
            MechaCombatPhase phase = _aegis?.IsRampage == true
                ? MechaCombatPhase.Unleashed
                : CurrentPhase;
            SetCombatPhase(phase, isPiloted, threatDetected);
        }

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
                ? 1.0f
                : Mathf.Clamp(1.0f - (remaining / duration), 0.0f, 1.0f);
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
        CurrentPhase = MechaCombatPhase.Omni;
        CurrentBranch = MechaWeaponBranch.F;
        CurrentSocket = MechaWeaponSocket.Back;
        CurrentState = MechaWeaponHolsterState.Holstered;
        ApplyPhasePose(MechaCombatPhase.Omni);
        ApplyHolsteredPose();
    }

    public bool RequestDeploy()
    {
        if (CurrentState != MechaWeaponHolsterState.Holstered)
            return false;

        CurrentBranch = MechaWeaponBranch.C;
        MoveWeaponToSocket(MechaWeaponSocket.Hands);
        return true;
    }

    public bool RequestStow()
    {
        if (CurrentState != MechaWeaponHolsterState.Equipped)
            return false;

        CurrentBranch = MechaWeaponBranch.F;
        MoveWeaponToSocket(MechaWeaponSocket.Back);
        return true;
    }

    public bool CancelDeployment()
    {
        if (CurrentState != MechaWeaponHolsterState.Deploying)
            return false;

        _transitionRemaining = 0.0f;
        CurrentSocket = MechaWeaponSocket.Back;
        ChangeState(MechaWeaponHolsterState.Holstered);
        ApplyHolsteredPose();
        return true;
    }

    public void SetCombatPhase(MechaCombatPhase phase, bool isPiloted, bool threatDetected)
    {
        if (!Enum.IsDefined(phase))
            throw new ArgumentOutOfRangeException(nameof(phase), phase, "Unknown A.E.G.I.S. combat phase.");

        CurrentPhase = phase;
        ApplyPhasePose(phase);
        _lastPilotedState = isPiloted;
        _lastThreatDetected = threatDetected;
        LastDecision = EvaluateDecision(new MechaWeaponDecisionInput(
            phase == MechaCombatPhase.Unleashed,
            isPiloted,
            threatDetected,
            _handsSocket is not null,
            _shouldersSocket is not null));
        CurrentBranch = LastDecision.Branch;
        MoveWeaponToSocket(GetSocketForBranch(CurrentBranch));
    }

    public static MechaWeaponDecision EvaluateDecision(in MechaWeaponDecisionInput input)
    {
        int a = (input.IsUnleashed ? 1 : 0) +
            (input.IsPiloted ? 1 : 0) +
            (input.ThreatDetected ? 1 : 0) +
            (input.HandsAvailable ? 1 : 0) +
            (input.ShouldersAvailable ? 1 : 0);
        const int inputCount = 5;
        int b = inputCount - a;
        float supportRatio = (float)a / (a + b);

        int cScore = 0;
        int dScore = 0;
        int fScore = 0;
        bool rule1 = input.IsUnleashed && input.ThreatDetected;
        bool rule2 = input.IsUnleashed && !input.ThreatDetected;
        bool rule3 = input.IsPiloted && input.HandsAvailable;
        bool rule4 = input.ThreatDetected && input.ShouldersAvailable;
        bool rule5 = !input.IsUnleashed && !input.IsPiloted;
        if (rule1)
            cScore++; // Rule 1: unleashed under threat favors hands (C).
        if (rule2)
            dScore++; // Rule 2: unleashed without a threat favors shoulder mounting (D).
        if (rule3)
            cScore++; // Rule 3: a piloted frame with hand sockets favors the wielding pose (C).
        if (rule4)
            dScore++; // Rule 4: a threat with shoulder capacity favors the braced pose (D).
        if (rule5)
            fScore++; // Rule 5: idle Omni returns the weapon to the back (F).

        if (supportRatio < MinimumSupportRatio)
        {
            return new MechaWeaponDecision(
                MechaWeaponBranch.F,
                a,
                b,
                supportRatio,
                "Threshold fallback below 60%.");
        }

        MechaWeaponBranch branch = SelectBranch(cScore, dScore, fScore);
        string appliedRules = branch switch
        {
            MechaWeaponBranch.C => rule1 && rule3 ? "R1+R3" : rule1 ? "R1" : "R3",
            MechaWeaponBranch.D => rule2 && rule4 ? "R2+R4" : rule2 ? "R2" : "R4",
            _ => rule5 ? "R5" : "F fallback"
        };
        string appliedRule = branch switch
        {
            MechaWeaponBranch.C when cScore == dScore && cScore == fScore =>
                $"{appliedRules}; tie C>D>F.",
            MechaWeaponBranch.C when cScore == dScore =>
                $"{appliedRules}; tie C>D.",
            MechaWeaponBranch.C when cScore == fScore =>
                $"{appliedRules}; tie C>F.",
            MechaWeaponBranch.C => appliedRules,
            MechaWeaponBranch.D when dScore == fScore =>
                $"{appliedRules}/{(rule5 ? "R5" : "F")}; tie D>F.",
            MechaWeaponBranch.D => appliedRules,
            _ => appliedRules
        };
        return new MechaWeaponDecision(branch, a, b, supportRatio, appliedRule);
    }

    private void OnPilotFusionChanged(bool isPiloted)
    {
        if (_aegis?.IsRampage == true)
        {
            SetCombatPhase(MechaCombatPhase.Unleashed, false, true);
            return;
        }

        SetCombatPhase(MechaCombatPhase.Omni, isPiloted, false);
    }

    private void OnPilotEjected()
    {
        if (_aegis?.IsRampage == true)
            SetCombatPhase(MechaCombatPhase.Unleashed, false, true);
        else
            SetCombatPhase(MechaCombatPhase.Omni, false, false);
    }

    private void OnRampageStarted()
    {
        SetCombatPhase(MechaCombatPhase.Unleashed, false, true);
    }

    private void OnRampageEnded()
    {
        SetCombatPhase(MechaCombatPhase.Omni, false, false);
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

        visual.Position = _backSocket?.Position ?? _holsteredPosition;
        visual.Rotation = new Vector3(0.0f, Mathf.Pi * 0.5f, -0.18f);
        visual.Scale = _holsteredScale;
        visual.Visible = false;
    }

    private void ApplyEquippedPose()
    {
        Node3D? visual = _weaponVisual;
        if (visual is null)
            return;

        visual.Position = GetSocketPosition(CurrentSocket);
        visual.Rotation = GetSocketRotation(CurrentSocket);
        visual.Scale = _equippedScale;
        visual.Visible = true;
    }

    private void ApplyPose(Node3D visual, float equippedProgress)
    {
        float smooth = equippedProgress * equippedProgress * (3.0f - 2.0f * equippedProgress);
        visual.Position = _transitionStartPosition.Lerp(_transitionTargetPosition, smooth);
        visual.Scale = _transitionStartScale.Lerp(_transitionTargetScale, smooth);
        visual.Rotation = _transitionStartRotation.Lerp(_transitionTargetRotation, smooth);
        visual.Visible = true;
    }

    private void MoveWeaponToSocket(MechaWeaponSocket socket)
    {
        Node3D visual = _weaponVisual
            ?? throw new InvalidOperationException("The weapon visual is not initialized.");
        bool alreadyMovingToSocket = CurrentSocket == socket &&
            (socket == MechaWeaponSocket.Back
                ? CurrentState is MechaWeaponHolsterState.Holstered or MechaWeaponHolsterState.Stowing
                : CurrentState is MechaWeaponHolsterState.Equipped or MechaWeaponHolsterState.Deploying);
        if (alreadyMovingToSocket)
            return;

        CurrentSocket = socket;
        if (socket == MechaWeaponSocket.Back && CurrentState == MechaWeaponHolsterState.Holstered)
        {
            ApplyHolsteredPose();
            return;
        }

        _transitionStartPosition = visual.Position;
        _transitionStartRotation = visual.Rotation;
        _transitionStartScale = visual.Scale;
        _transitionTargetPosition = GetSocketPosition(socket);
        _transitionTargetRotation = GetSocketRotation(socket);
        _transitionTargetScale = socket == MechaWeaponSocket.Back ? _holsteredScale : _equippedScale;
        _transitionRemaining = socket == MechaWeaponSocket.Back ? StowSeconds : DeploySeconds;
        visual.Visible = true;
        ChangeState(socket == MechaWeaponSocket.Back
            ? MechaWeaponHolsterState.Stowing
            : MechaWeaponHolsterState.Deploying);
    }

    private Vector3 GetSocketPosition(MechaWeaponSocket socket)
    {
        return socket switch
        {
            MechaWeaponSocket.Back => _backSocket?.Position ?? _holsteredPosition,
            MechaWeaponSocket.Hands => _handsSocket?.Position ?? _equippedPosition,
            MechaWeaponSocket.Shoulders => _shouldersSocket?.Position ?? _equippedPosition,
            _ => throw new ArgumentOutOfRangeException(nameof(socket))
        };
    }

    private Vector3 GetSocketRotation(MechaWeaponSocket socket)
    {
        return socket switch
        {
            MechaWeaponSocket.Back => _backSocket?.Rotation ?? new Vector3(0.0f, Mathf.Pi * 0.5f, -0.18f),
            MechaWeaponSocket.Hands => _handsSocket?.Rotation ?? Vector3.Zero,
            MechaWeaponSocket.Shoulders => _shouldersSocket?.Rotation ?? Vector3.Zero,
            _ => throw new ArgumentOutOfRangeException(nameof(socket))
        };
    }

    private static MechaWeaponSocket GetSocketForBranch(MechaWeaponBranch branch)
    {
        return branch switch
        {
            MechaWeaponBranch.C => MechaWeaponSocket.Hands,
            MechaWeaponBranch.D => MechaWeaponSocket.Shoulders,
            MechaWeaponBranch.F => MechaWeaponSocket.Back,
            _ => throw new ArgumentOutOfRangeException(nameof(branch))
        };
    }

    private static MechaWeaponBranch SelectBranch(int cScore, int dScore, int fScore)
    {
        if (cScore >= dScore && cScore >= fScore && cScore > 0)
            return MechaWeaponBranch.C;
        if (dScore >= fScore && dScore > 0)
            return MechaWeaponBranch.D;
        return MechaWeaponBranch.F;
    }

    private void ApplyPhasePose(MechaCombatPhase phase)
    {
        Node3D? poseRoot = _poseRoot;
        if (poseRoot is null)
            return;

        if (phase == MechaCombatPhase.Unleashed)
        {
            poseRoot.Position = _omniPosePosition + new Vector3(0.0f, -0.12f, 0.0f);
            poseRoot.Rotation = _omniPoseRotation + new Vector3(-0.12f, 0.0f, 0.0f);
            poseRoot.Scale = _omniPoseScale * new Vector3(1.06f, 0.92f, 1.08f);
            return;
        }

        poseRoot.Position = _omniPosePosition;
        poseRoot.Rotation = _omniPoseRotation;
        poseRoot.Scale = _omniPoseScale;
    }
}
