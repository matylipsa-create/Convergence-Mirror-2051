using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.World;

[GlobalClass]
public partial class ActTransitionManager : Node
{
    private readonly HashSet<string> _closedBreaches = new(StringComparer.OrdinalIgnoreCase);
    private BreachContainmentManager? _breachManager;

    [Signal]
    public delegate void ActTwoAvailableEventHandler();

    [Signal]
    public delegate void ActTwoStartedEventHandler();

    public bool OmniosFusionDefeated { get; private set; }
    public bool HasStartedActTwo { get; private set; }
    public int ClosedBreachCount => _closedBreaches.Count;
    public bool IsActTwoAvailable => ClosedBreachCount == BreachContainmentManager.AllBreaches.Count &&
        OmniosFusionDefeated;

    public void BindBreachManager(BreachContainmentManager breachManager)
    {
        ArgumentNullException.ThrowIfNull(breachManager);
        if (_breachManager == breachManager)
            return;
        if (_breachManager is not null && GodotObject.IsInstanceValid(_breachManager))
            _breachManager.BreachContained -= OnBreachContained;

        _breachManager = breachManager;
        _breachManager.BreachContained += OnBreachContained;
    }

    public override void _ExitTree()
    {
        if (_breachManager is not null && GodotObject.IsInstanceValid(_breachManager))
            _breachManager.BreachContained -= OnBreachContained;
        _breachManager = null;
    }

    public bool RecordBreachClosed(string breachId)
    {
        _ = BreachContainmentManager.GetBreach(breachId);
        bool added = _closedBreaches.Add(breachId);
        if (added)
            NotifyIfReady();
        return added;
    }

    public bool RecordOmniosFusionDefeated()
    {
        if (OmniosFusionDefeated)
            return false;

        OmniosFusionDefeated = true;
        NotifyIfReady();
        return true;
    }

    public bool TryStartActTwo(bool cinematicConfirmed)
    {
        if (!cinematicConfirmed || !IsActTwoAvailable || HasStartedActTwo)
            return false;

        HasStartedActTwo = true;
        EmitSignal(SignalName.ActTwoStarted);
        return true;
    }

    private void NotifyIfReady()
    {
        if (IsActTwoAvailable)
            EmitSignal(SignalName.ActTwoAvailable);
    }

    private void OnBreachContained(string breachId, int rider) =>
        RecordBreachClosed(breachId);
}
