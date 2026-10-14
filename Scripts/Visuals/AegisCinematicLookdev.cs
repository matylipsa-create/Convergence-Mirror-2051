using System;
using Godot;
using Sinerys.Combat;

namespace Sinerys.Visuals;

[GlobalClass]
public partial class AegisCinematicLookdev : Node3D
{
    [Export]
    public NodePath AegisPath { get; set; } = new("../Aegis");

    [Export]
    public NodePath ReversoPath { get; set; } = new("../Reverso");

    private AegisController _aegis = null!;
    private ReversoAI _reverso = null!;

    public override void _Ready()
    {
        _aegis = GetNodeOrNull<AegisController>(AegisPath)
            ?? throw new InvalidOperationException($"Could not resolve A.E.G.I.S. at '{AegisPath}'.");
        _reverso = GetNodeOrNull<ReversoAI>(ReversoPath)
            ?? throw new InvalidOperationException($"Could not resolve Reverso at '{ReversoPath}'.");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
            return;

        switch (key.Keycode)
        {
            case Key.R:
                _aegis.ApplyDamage(_aegis.CurrentHp);
                break;
            case Key.Q:
                GD.Print($"[Reverso] {_reverso.SpeakRandom()}");
                _reverso.AdvancePointZero(25.0f);
                GD.Print($"[Punto Cero] {_reverso.PointZeroCharge:0}%");
                break;
        }
    }
}
