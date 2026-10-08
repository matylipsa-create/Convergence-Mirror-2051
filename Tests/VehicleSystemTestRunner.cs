using System;
using Godot;
using Sinerys.Vision.Vehicles;

namespace ConquerOfDarkness.Tests;

public partial class VehicleSystemTestRunner : Node
{
    private int _passed;

    public override void _Ready()
    {
        try
        {
            VehicleManager manager = GetNode<VehicleManager>("/root/VehicleManager");
            RunTest("The four generic vehicle chassis load", () =>
            {
                Assert(manager.Fleet.Count == 4, "The vehicle roster must contain exactly four chassis.");
                Assert(manager.GetVehicle("vehicle_agile").Category == "land", "The land chassis category is incorrect.");
                Assert(manager.GetVehicle("vehicle_amphibious").Category == "amphibious", "The amphibious chassis category is incorrect.");
                Assert(manager.GetVehicle("vehicle_hover").Category == "hover", "The hover chassis category is incorrect.");
                Assert(manager.GetVehicle("vehicle_interdimensional").Category == "interdimensional",
                    "The interdimensional chassis category is incorrect.");
            });

            RunTest("Hangar modules affect supported vehicle stats", () =>
            {
                Assert(manager.TrySelectVehicle("vehicle_hover"), "The hover chassis could not be selected.");
                float baseFirepower = manager.GetEffectiveStat("firepower");
                Assert(manager.TryApplyModule("weapons", "Pulse array"), "The supported weapon module was rejected.");
                Assert(manager.GetEffectiveStat("firepower") > baseFirepower, "The weapon module did not raise firepower.");
                float baseSpeed = manager.GetEffectiveStat("speed");
                Assert(manager.TryApplyModule("engine", "Vector drive"), "The supported engine module was rejected.");
                Assert(manager.GetEffectiveStat("speed") > baseSpeed, "The engine module did not raise speed.");
            });

            RunTest("Arcade streaks apply bounded multipliers and scrap", () =>
            {
                manager.StartVehicleStage(VehicleManager.VehicleType.Hovercraft);
                manager.AwardArcadeAction(100, 1);
                manager.AwardArcadeAction(100, 0);
                manager.AwardArcadeAction(100, 1);
                Assert(manager.VehicleScore == 400, "The third streak action should receive a x2 multiplier.");
                Assert(manager.ScrapCollected == 2, "Arcade scrap rewards were not tracked.");
                Assert(manager.ScoreMultiplier == 2, "The current multiplier was not advanced.");
                manager.RegisterVehicleHit();
                Assert(manager.ScoreMultiplier == 1, "A collision did not reset the score multiplier.");
                manager.EndVehicleStage();
            });

            GD.Print($"Vehicle system tests: PASS; passed={_passed}/3.");
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            GD.PushError($"Vehicle system tests failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private void RunTest(string name, Action test)
    {
        test();
        _passed++;
        GD.Print($"PASS: {name}");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
