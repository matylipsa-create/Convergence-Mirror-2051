using System;
using System.Collections.Generic;
using ConquerOfDarkness.Core;
using Godot;

namespace ConquerOfDarkness.Modes.PvPvE;

public readonly record struct MatchState(
    int CurrentDeaths,
    int AlivePlayers,
    bool FinalPhaseTriggered,
    float BattlefieldRadius);

[GlobalClass]
public partial class PvPvEMatchDirector : Node3D
{
    [Signal]
    public delegate void FinalPhaseStartedEventHandler(int currentDeaths, int alivePlayers);

    [Signal]
    public delegate void BattlefieldRadiusChangedEventHandler(float currentRadius);

    [Export]
    public int MaxPlayers { get; set; } = 16;

    [Export]
    public int SquadCount { get; set; } = 4;

    [Export]
    public int MaxDeaths { get; set; } = 100;

    [Export]
    public int FinalPhaseThreshold { get; set; } = 4;

    [Export(PropertyHint.Range, "1.0,1000.0,1.0")]
    public float InitialBattlefieldRadius { get; set; } = 100.0f;

    [Export(PropertyHint.Range, "1.0,1000.0,1.0")]
    public float MinimumBattlefieldRadius { get; set; } = 20.0f;

    [Export(PropertyHint.Range, "1.0,600.0,1.0")]
    public float BattlefieldShrinkDurationSeconds { get; set; } = 60.0f;

    public int CurrentDeaths { get; private set; }

    public int AlivePlayers { get; private set; }

    public float CurrentBattlefieldRadius { get; private set; }

    public bool FinalPhaseTriggered { get; private set; }

    private Vector3 _initialScale;
    private EventBus? _eventBus;
    private float _shrinkProgress;
    private readonly HashSet<long> _disconnectedPeers = new();

    public override void _Ready()
    {
        _initialScale = Scale;
        ValidateConfiguration();

        AlivePlayers = MaxPlayers;
        CurrentBattlefieldRadius = InitialBattlefieldRadius;
        _eventBus = TryGetEventBus();
    }

    public override void _Process(double delta)
    {
        if (!FinalPhaseTriggered || _shrinkProgress >= 1.0f)
        {
            return;
        }

        if (!double.IsFinite(delta) || delta < 0.0)
        {
            GD.PushWarning($"[PvPvEMatchDirector] Ignoring invalid process delta: {delta}.");
            return;
        }

        _shrinkProgress = Mathf.Min(
            1.0f,
            _shrinkProgress + (float)delta / BattlefieldShrinkDurationSeconds);

        CurrentBattlefieldRadius = Mathf.Lerp(
            InitialBattlefieldRadius,
            MinimumBattlefieldRadius,
            _shrinkProgress);
        Scale = _initialScale * (CurrentBattlefieldRadius / InitialBattlefieldRadius);

        EmitSignal(SignalName.BattlefieldRadiusChanged, CurrentBattlefieldRadius);
    }

    public bool RegisterDeath()
    {
        if (AlivePlayers <= 0)
        {
            return false;
        }

        CurrentDeaths = SaturatingAdd(CurrentDeaths, 1);
        AlivePlayers--;
        CheckFinalPhase();
        return true;
    }

    public bool RegisterRageQuit()
    {
        return RegisterParticipantDeparture();
    }

    public bool RegisterDisconnect(long peerId)
    {
        if (peerId <= 0)
            throw new ArgumentOutOfRangeException(nameof(peerId), "Peer id must be positive.");
        if (!_disconnectedPeers.Add(peerId))
            return false;

        return RegisterParticipantDeparture();
    }

    private bool RegisterParticipantDeparture()
    {
        if (AlivePlayers <= 0)
            return false;

        AlivePlayers--;
        CheckFinalPhase();
        return true;
    }

    public MatchState GetState() =>
        new(CurrentDeaths, AlivePlayers, FinalPhaseTriggered, CurrentBattlefieldRadius);

    private void CheckFinalPhase()
    {
        if (FinalPhaseTriggered ||
            (CurrentDeaths < MaxDeaths && AlivePlayers > FinalPhaseThreshold))
        {
            return;
        }

        FinalPhaseTriggered = true;
        EmitSignal(SignalName.FinalPhaseStarted, CurrentDeaths, AlivePlayers);

        if (_eventBus is not null && GodotObject.IsInstanceValid(_eventBus))
        {
            _eventBus.EmitGambitExecuted("OmmniosInvocation");
            _eventBus.EmitGambitExecuted("BattlefieldShrink");
        }

        GD.Print(
            $"[PvPvEMatchDirector] Final phase started: " +
            $"{CurrentDeaths} deaths, {AlivePlayers} players alive.");
    }

    private void ValidateConfiguration()
    {
        if (MaxPlayers <= 0)
        {
            throw new InvalidOperationException("MaxPlayers must be greater than zero.");
        }

        if (SquadCount <= 0 || SquadCount > MaxPlayers)
        {
            throw new InvalidOperationException("SquadCount must be between 1 and MaxPlayers.");
        }

        if (MaxDeaths <= 0)
        {
            throw new InvalidOperationException("MaxDeaths must be greater than zero.");
        }

        if (FinalPhaseThreshold < 0 || FinalPhaseThreshold > MaxPlayers)
        {
            throw new InvalidOperationException(
                "FinalPhaseThreshold must be between zero and MaxPlayers.");
        }

        if (!float.IsFinite(InitialBattlefieldRadius) ||
            !float.IsFinite(MinimumBattlefieldRadius) ||
            InitialBattlefieldRadius <= 0.0f ||
            MinimumBattlefieldRadius <= 0.0f ||
            MinimumBattlefieldRadius > InitialBattlefieldRadius)
        {
            throw new InvalidOperationException(
                "Battlefield radii must be finite and positive, and the minimum cannot exceed the initial radius.");
        }

        if (!float.IsFinite(BattlefieldShrinkDurationSeconds) ||
            BattlefieldShrinkDurationSeconds <= 0.0f)
        {
            throw new InvalidOperationException(
                "BattlefieldShrinkDurationSeconds must be finite and greater than zero.");
        }

        if (!float.IsFinite(_initialScale.X) ||
            !float.IsFinite(_initialScale.Y) ||
            !float.IsFinite(_initialScale.Z) ||
            _initialScale.X <= 0.0f ||
            _initialScale.Y <= 0.0f ||
            _initialScale.Z <= 0.0f)
        {
            throw new InvalidOperationException(
                "Director scale must be finite and positive on all axes.");
        }
    }

    private static int SaturatingAdd(int value, int increment) =>
        (int)Math.Min((long)value + increment, int.MaxValue);

    private static EventBus? TryGetEventBus()
    {
        try
        {
            EventBus eventBus = EventBus.Instance;
            if (GodotObject.IsInstanceValid(eventBus))
            {
                return eventBus;
            }
        }
        catch (InvalidOperationException)
        {
            GD.PushError(
                "[PvPvEMatchDirector] EventBus.Instance is unavailable; " +
                "match events will remain local.");
        }

        return null;
    }
}
