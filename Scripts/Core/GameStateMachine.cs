using System;
using ConquerOfDarkness;
using Godot;
using Sinerys.Vision.Core;
using GlobalGameMode = Sinerys.Vision.Core.GameMode;
using GlobalGameState = Sinerys.Vision.Core.GameState;

namespace Convergence.Core;

public enum MissionFlowState
{
    Lobby,
    Deploying,
    InBreach,
    Extraction,
    Summary
}

public enum HorrorLevel
{
    Calm,
    Unease,
    Dread,
    Terror
}

public partial class GameStateMachine : Node
{
    private GlobalManager? _globalManager;
    private HorrorDirector? _director;

    [Signal]
    public delegate void StateChangedEventHandler(int newState, int oldState);

    public MissionFlowState CurrentState { get; private set; } = MissionFlowState.Lobby;
    public HorrorLevel CurrentHorror => Director.CurrentHorror;
    public HorrorDirector Director => _director
        ?? throw new InvalidOperationException("GameStateMachine has not been configured.");

    public void Configure(HorrorDirector director)
    {
        _director = director ?? throw new ArgumentNullException(nameof(director));
    }

    public override void _Ready()
    {
        _globalManager = GetNodeOrNull<GlobalManager>("/root/GlobalManager")
            ?? throw new InvalidOperationException("GameStateMachine requires the GlobalManager autoload.");
        _globalManager.StateChanged += OnGlobalStateChanged;
        _globalManager.ModeChanged += OnGlobalModeChanged;
        SynchronizeWithGlobalState(_globalManager.CurrentState);
        GD.Print("[GameStateMachine] Initialized in Lobby.");
    }

    public override void _ExitTree()
    {
        if (_globalManager is not null && GodotObject.IsInstanceValid(_globalManager))
        {
            _globalManager.StateChanged -= OnGlobalStateChanged;
            _globalManager.ModeChanged -= OnGlobalModeChanged;
        }
    }

    public void ChangeState(MissionFlowState newState)
    {
        if (!IsTransitionAllowed(CurrentState, newState))
        {
            throw new InvalidOperationException(
                $"Mission flow transition from {CurrentState} to {newState} is not allowed.");
        }

        ApplyState(newState);
    }

    public void DeployToBreach() => ChangeState(MissionFlowState.Deploying);

    public void StartMission() => ChangeState(MissionFlowState.InBreach);

    public void StartExtraction() => ChangeState(MissionFlowState.Extraction);

    public void CompleteRun() => ChangeState(MissionFlowState.Summary);

    public void ReturnToLobby() => ApplyState(MissionFlowState.Lobby);

    private void OnGlobalModeChanged(GlobalGameMode newMode, GlobalGameMode oldMode)
    {
        if ((newMode is GlobalGameMode.PortalCombat or GlobalGameMode.HordeSurvival or GlobalGameMode.PvPvE) &&
            CurrentState is MissionFlowState.Lobby or MissionFlowState.Summary)
        {
            ApplyState(MissionFlowState.Deploying);
        }
    }

    private void OnGlobalStateChanged(GlobalGameState newState, GlobalGameState oldState)
    {
        if (!Enum.IsDefined(newState))
            throw new ArgumentOutOfRangeException(nameof(newState), newState, "Unknown global game state.");

        SynchronizeWithGlobalState(newState);
    }

    private void SynchronizeWithGlobalState(GlobalGameState state)
    {
        switch (state)
        {
            case GlobalGameState.MainMenu:
            case GlobalGameState.CampaignMap:
            case GlobalGameState.ShelterCamp:
                ApplyState(MissionFlowState.Lobby);
                break;
            case GlobalGameState.Combat:
            case GlobalGameState.Horde:
            case GlobalGameState.PvPvE:
            case GlobalGameState.VehicleBonus:
                ApplyState(MissionFlowState.InBreach);
                break;
            case GlobalGameState.GameOver:
                ApplyState(MissionFlowState.Summary);
                break;
            case GlobalGameState.Boot:
            case GlobalGameState.Paused:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(state), state, "Unknown global game state.");
        }
    }

    private void ApplyState(MissionFlowState newState)
    {
        if (CurrentState == newState)
            return;

        MissionFlowState previousState = CurrentState;
        CurrentState = newState;
        Director.SetHorrorLevel(GetHorrorForState(newState));
        EmitSignal(SignalName.StateChanged, (int)newState, (int)previousState);
        GD.Print($"[GameStateMachine] {previousState} -> {newState}; horror: {CurrentHorror}.");
    }

    private static HorrorLevel GetHorrorForState(MissionFlowState state)
    {
        return state switch
        {
            MissionFlowState.Lobby or MissionFlowState.Summary => HorrorLevel.Calm,
            MissionFlowState.Deploying => HorrorLevel.Unease,
            MissionFlowState.InBreach => HorrorLevel.Dread,
            MissionFlowState.Extraction => HorrorLevel.Terror,
            _ => throw new ArgumentOutOfRangeException(nameof(state))
        };
    }

    private static bool IsTransitionAllowed(MissionFlowState current, MissionFlowState next)
    {
        return current switch
        {
            MissionFlowState.Lobby => next == MissionFlowState.Deploying,
            MissionFlowState.Deploying =>
                next is MissionFlowState.InBreach or MissionFlowState.Lobby,
            MissionFlowState.InBreach =>
                next is MissionFlowState.Extraction or MissionFlowState.Summary or MissionFlowState.Lobby,
            MissionFlowState.Extraction =>
                next is MissionFlowState.Summary or MissionFlowState.Lobby,
            MissionFlowState.Summary =>
                next is MissionFlowState.Lobby or MissionFlowState.Deploying,
            _ => false
        };
    }
}
