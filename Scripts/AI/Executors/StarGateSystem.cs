using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class StarGateSystem : GambitExecutor
{
    public override StringName ExecutorId => "star_gate";
    protected override GambitAction HandledAction => GambitAction.CloseStarGate;

    private readonly System.Collections.Generic.Dictionary<string, int> _gatePhases = new();

    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        if (context.StarGate is not { } gate || !GodotObject.IsInstanceValid(gate))
            return false;

        string gateKey = $"{context.NpcId}:{gate.GetInstanceId()}";
        int phase = _gatePhases.TryGetValue(gateKey, out int currentPhase) ? currentPhase : 0;
        if (phase == 0)
        {
            _gatePhases[gateKey] = 1;
            gate.SetMeta("StarGatePhase", 1);
            return true;
        }

        // TODO: Replace phase-two metadata with the authoritative world gate closure operation.
        gate.SetMeta("StarGatePhase", 2);
        gate.SetMeta("StarGateCloseRequested", true);
        _gatePhases.Remove(gateKey);
        return true;
    }
}
