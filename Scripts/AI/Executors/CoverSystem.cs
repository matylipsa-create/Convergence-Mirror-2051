using System;
using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class CoverSystem : GambitExecutor
{
    public override StringName ExecutorId => "cover";
    protected override GambitAction HandledAction => GambitAction.TakeCover;

    [Export(PropertyHint.Range, "1.0,100.0,0.5")]
    public float SearchRadius { get; set; } = 20.0f;

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        if (!context.Npc.IsInsideTree())
            return false;

        Node3D? bestCover = null;
        float bestDistanceSquared = SearchRadius * SearchRadius;
        foreach (Node node in context.Npc.GetTree().GetNodesInGroup("Cover"))
        {
            if (node is not Node3D cover || !GodotObject.IsInstanceValid(cover))
                continue;

            float distanceSquared = context.Npc.GlobalPosition.DistanceSquaredTo(cover.GlobalPosition);
            if (distanceSquared >= bestDistanceSquared)
                continue;

            bestCover = cover;
            bestDistanceSquared = distanceSquared;
        }

        if (bestCover is null)
            return false;

        context.Npc.SetMeta("GambitCoverTarget", bestCover.GetPath());
        context.Npc.SetMeta("GambitCoverPosition", bestCover.GlobalPosition);
        context.SetTarget?.Invoke(bestCover);
        GetNavigationAgentTarget(context.Npc, bestCover.GlobalPosition);
        return true;
    }
}
