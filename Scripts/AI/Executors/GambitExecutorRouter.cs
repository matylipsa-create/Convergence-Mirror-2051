using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class GambitExecutorRouter : Node, IGambitActionExecutor
{
    private readonly Dictionary<GambitAction, GambitExecutor> _executors = new();
    private GambitExecutorContext? _context;

    public override void _Ready()
    {
        foreach (Node child in GetChildren())
        {
            if (child is GambitExecutor executor)
                Register(executor);
        }
    }

    public void Register(GambitExecutor executor)
    {
        ArgumentNullException.ThrowIfNull(executor);
        if (_executors.TryGetValue(executor.Action, out GambitExecutor? existing) &&
            existing != executor)
        {
            throw new InvalidOperationException(
                $"More than one Gambit executor handles action '{executor.Action}'.");
        }

        _executors[executor.Action] = executor;
    }

    public void SetContext(GambitExecutorContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    public bool CanExecuteGambitAction(GambitAction action) =>
        _executors.TryGetValue(action, out GambitExecutor? executor) &&
        GodotObject.IsInstanceValid(executor);

    public bool TryExecuteGambitAction(GambitAction action)
    {
        if (_context is not { } context ||
            !_executors.TryGetValue(action, out GambitExecutor? executor) ||
            !GodotObject.IsInstanceValid(executor))
        {
            return false;
        }

        executor.SetExecutionContext(context);
        return executor.TryExecuteGambitAction(action);
    }
}
