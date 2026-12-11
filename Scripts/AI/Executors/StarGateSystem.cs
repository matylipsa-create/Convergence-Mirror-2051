using Godot;

namespace ConquerOfDarkness.AI.Executors;

[GlobalClass]
public partial class StarGateSystem : GambitExecutor
{
    public override StringName ExecutorId => "star_gate";
    protected override GambitAction HandledAction => GambitAction.CloseStarGate;

    private readonly System.Collections.Generic.Dictionary<string, int> _gatePhases = new();

    // Two-phase gambit against a world gate:
    //   phase 1 — destabilize: stamp phase metadata, gate stays open.
    //   phase 2 — authoritative closure via the StarGate world node, which
    //             disables portal collisions, hides visuals, and stamps
    //             closed metadata. Legacy/plain nodes (no StarGate script)
    //             fall back to the metadata request so old scenes keep
    //             working until they adopt a StarGate node.
    protected override bool ExecuteCore(GambitExecutorContext context)
    {
        if (context.StarGate is not { } gate || !GodotObject.IsInstanceValid(gate))
            return false;

        string gateKey = $"{context.NpcId}:{gate.GetInstanceId()}";
        int phase = _gatePhases.TryGetValue(gateKey, out int currentPhase) ? currentPhase : 0;
        if (phase == 0)
        {
            _gatePhases[gateKey] = 1;
            gate.SetMeta(StarGate.MetaPhase, 1);
            return true;
        }

        if (gate is StarGate worldGate)
        {
            // Close() is idempotent; success = the gambit reached closure,
            // even if another executor closed the gate first.
            worldGate.Close();
        }
        else
        {
            gate.SetMeta(StarGate.MetaPhase, 2);
            gate.SetMeta(StarGate.MetaCloseRequested, true);
        }
        _gatePhases.Remove(gateKey);
        return true;
    }
}
