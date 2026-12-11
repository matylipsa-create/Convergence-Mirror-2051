using Godot;
using System;

namespace ConquerOfDarkness.AI.Executors;

/// <summary>
/// Authoritative world gate: the single owner of a star gate's open/closed
/// state. StarGateSystem (gambit executor) drives the two-phase sequence;
/// this node performs the actual closure: disables the portal CollisionShape3D
/// children, hides the visual mesh instances, and stamps closed metadata.
/// Idempotent and deterministic — repeated Close() calls are no-ops.
/// </summary>
[GlobalClass]
public partial class StarGate : Node3D
{
    public const string MetaClosed = "StarGateClosed";
    public const string MetaCloseRequested = "StarGateCloseRequested";
    public const string MetaPhase = "StarGatePhase";

    private bool _closed;

    public bool IsClosed => _closed;

    /// <summary>Group lookup is cached by the caller at spawn, never per-frame.</summary>
    public override void _Ready()
    {
        AddToGroup("StarGates");
        _closed = HasMeta(MetaClosed) && GetMeta(MetaClosed).AsBool();
    }

    /// <summary>Closes the gate. Returns true only on the open->closed transition.</summary>
    public bool Close()
    {
        if (_closed)
            return false;

        _closed = true;
        SetMeta(MetaClosed, true);
        SetMeta(MetaPhase, 2);

        foreach (Node child in GetChildren())
        {
            if (child is CollisionShape3D shape)
                shape.Disabled = true;
            else if (child is MeshInstance3D mesh)
                mesh.Visible = false;
        }

        GD.Print($"[StarGate] Portal cerrado (autoridad en {Name}).");
        return true;
    }
}
