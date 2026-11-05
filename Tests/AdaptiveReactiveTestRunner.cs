using System;
using Godot;
using Sinerys.Vision.Core;

namespace ConquerOfDarkness;

public partial class AdaptiveReactiveTestRunner : Node
{
    private int _failures;

    public override void _Ready()
    {
        AssertEqual(1, GlobalManager.CalculatePlayerCount(0), "single-player count");
        AssertEqual(4, GlobalManager.CalculatePlayerCount(3), "host plus three peers");
        AssertEqual(1.0f, GlobalManager.CalculateCoopDamageMultiplier(1), "single-player scaling");
        AssertEqual(1.5f, GlobalManager.CalculateCoopDamageMultiplier(2), "two-player scaling");
        AssertEqual(2.5f, GlobalManager.CalculateCoopDamageMultiplier(4), "four-player scaling");
        AssertEqual(2.5f, GlobalManager.CalculateCoopDamageMultiplier(17), "bounded scaling");
        Assert(InputMap.HasAction("open_gallery"), "The shooting gallery input action is missing.");

        bool mappedToG = false;
        foreach (InputEvent inputEvent in InputMap.ActionGetEvents("open_gallery"))
        {
            if (inputEvent is InputEventKey key && key.PhysicalKeycode == Key.G)
            {
                mappedToG = true;
                break;
            }
        }
        Assert(mappedToG, "The shooting gallery action is not bound to G.");

        GD.Print($"Adaptive reactive tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases=8.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void AssertEqual(int expected, int actual, string name)
    {
        Assert(expected == actual, $"{name}: expected {expected}, got {actual}.");
    }

    private void AssertEqual(float expected, float actual, string name)
    {
        Assert(Mathf.IsEqualApprox(expected, actual), $"{name}: expected {expected}, got {actual}.");
    }

    private void Assert(bool condition, string message)
    {
        if (condition)
            return;

        _failures++;
        GD.PushError(message);
    }
}
