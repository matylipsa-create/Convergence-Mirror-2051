using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.AI.Executors;

public abstract partial class GambitExecutor : Node, IGambitActionExecutor
{
    private readonly Dictionary<string, ulong> _lastExecutionUsec = new(StringComparer.Ordinal);
    private GambitExecutorContext? _executionContext;
    private ulong _simulationUsec;

    [Signal]
    public delegate void ExecutionSucceededEventHandler(StringName executorId, StringName npcId);

    [Signal]
    public delegate void ExecutionFailedEventHandler(StringName executorId, StringName npcId);

    [Export(PropertyHint.Range, "0.0,120.0,0.1")]
    public float CooldownSeconds { get; set; } = 1.0f;

    public abstract StringName ExecutorId { get; }
    protected abstract GambitAction HandledAction { get; }
    public GambitAction Action => HandledAction;

    public override void _Process(double delta)
    {
        if (delta > 0.0)
            _simulationUsec += (ulong)(delta * 1_000_000.0);
    }

    public bool CanExecuteGambitAction(GambitAction action) => action == HandledAction;

    public void SetExecutionContext(GambitExecutorContext context)
    {
        _executionContext = context ?? throw new ArgumentNullException(nameof(context));
    }

    public bool TryExecuteGambitAction(GambitAction action)
    {
        return action == HandledAction &&
            _executionContext is { } context &&
            TryExecute(context);
    }

    public bool TryExecute(GambitExecutorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!GodotObject.IsInstanceValid(context.Npc) || string.IsNullOrWhiteSpace(context.NpcId))
        {
            EmitSignal(SignalName.ExecutionFailed, ExecutorId, new StringName("invalid-npc"));
            return false;
        }

        ulong now = _simulationUsec;
        if (_lastExecutionUsec.TryGetValue(context.NpcId, out ulong lastUse) &&
            now >= lastUse &&
            (now - lastUse) < (ulong)(Mathf.Max(CooldownSeconds, 0.0f) * 1_000_000.0f))
        {
            EmitSignal(SignalName.ExecutionFailed, ExecutorId, new StringName(context.NpcId));
            return false;
        }

        if (!ExecuteCore(context))
        {
            EmitSignal(SignalName.ExecutionFailed, ExecutorId, new StringName(context.NpcId));
            return false;
        }

        _lastExecutionUsec[context.NpcId] = now;
        EmitSignal(SignalName.ExecutionSucceeded, ExecutorId, new StringName(context.NpcId));
        MusicDirector? music = GetTree()?.GetFirstNodeInGroup("MusicDirector") as MusicDirector;
        music?.NotifyGambitAction(ExecutorId);
        return true;
    }

    protected abstract bool ExecuteCore(GambitExecutorContext context);

    protected Node3D? GetNavigationAgentTarget(Node3D npc, Vector3 target)
    {
        npc.SetMeta("GambitMoveTarget", target);
        NavigationAgent3D? agent = npc.GetNodeOrNull<NavigationAgent3D>("NavigationAgent3D");
        if (agent is null)
            return null;

        agent.TargetPosition = target;
        return npc;
    }

    protected static IReadOnlyList<Node3D> GetEnemies(GambitExecutorContext context)
    {
        if (context.NearbyEnemies.Count > 0)
            return context.NearbyEnemies;
        if (!GodotObject.IsInstanceValid(context.Npc) || !context.Npc.IsInsideTree())
            return Array.Empty<Node3D>();

        var enemies = new List<Node3D>();
        foreach (Node node in context.Npc.GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is Node3D enemy && GodotObject.IsInstanceValid(enemy))
                enemies.Add(enemy);
        }

        return enemies;
    }
}
