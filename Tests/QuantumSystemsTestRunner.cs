using System;
using Sinerys.Combat;
using ConquerOfDarkness.Physics;
using Godot;

namespace ConquerOfDarkness;

public partial class QuantumSystemsTestRunner : Node
{
    private int _passed;
    private int _failed;
    private KleinSpaceBreachSystem? _kleinBreach;
    private CharacterBody3D? _teleportActor;

    public override async void _Ready()
    {
        RunTest("Hydrodynamic drag opposes motion and is zero in vacuum", TestHydrodynamicMovement);
        RunTest("Antimatter generation is bounded by fuel and A.E.G.I.S. capacity", TestAntimatterEngine);
        RunTest("MHD shield spends energy and passes excess damage through", TestMhdShield);
        RunTest("A.E.G.I.S. integrates MHD mitigation and antimatter energy", TestAegisIntegration);
        RunTest("STF solidification is integrated with equipment mitigation state", TestNegentropyStf);
        RunTest("Zero-point converter is opt-in and capacity bounded", TestZeroPointEnergy);
        PrepareKleinBreachTest();

        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        RunTest("Klein breach refuses teleport when destination is blocked", TestBlockedKleinDestination);
        RunTest("Klein breach refuses teleport without a validation shape", TestUnconfiguredKleinDestination);
        GD.Print($"Quantum systems tests: {_passed}/{_passed + _failed} passed.");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private void TestHydrodynamicMovement()
    {
        HydrodynamicMovementSystem water = new()
        {
            MediumDensity = 1000.0f,
            DragCoefficient = 0.5f,
            CrossSectionArea = 2.0f,
            MassKilograms = 1000.0f
        };
        AddChild(water);
        Vector3 initial = new(10.0f, 0.0f, 0.0f);
        Vector3 dragged = water.ApplyDrag(initial, Vector3.Zero, 0.1f);
        Assert(dragged.X >= 0.0f && dragged.Length() < initial.Length(),
            "Water drag did not reduce speed without reversing direction.");

        water.MediumDensity = 0.0f;
        Vector3 vacuum = water.ApplyDrag(initial, Vector3.Zero, 0.1f);
        AssertEqual(initial, vacuum, "Vacuum velocity");
        Vector3 withThrust = water.ApplyDrag(
            initial,
            new Vector3(10000.0f, 0.0f, 0.0f),
            0.1f);
        Assert(withThrust.X > initial.X, "Thrust did not accelerate the body.");
    }

    private void TestAntimatterEngine()
    {
        AntimatterEngineSystem engine = new()
        {
            MaximumAntimatterGrams = 1.0f,
            InitialAntimatterGrams = 1.0f
        };
        AddChild(engine);
        float acceptedFuel = engine.Refuel(1.0f);
        AssertEqual(0.0f, acceptedFuel, "Refueling a full tank");

        Assert(engine.TryGenerateEnergy(1.0f, 100.0f, out float generated),
            "Fuel conversion failed despite available capacity.");
        AssertEqual(100.0f, generated, "Energy capacity cap");
        Assert(engine.CurrentAntimatterGrams > 0.0f,
            "The unconverted portion of requested fuel was consumed.");
        Assert(!engine.TryGenerateEnergy(
                engine.CurrentAntimatterGrams + 1.0f,
                100.0f,
                out float rejectedEnergy) &&
            rejectedEnergy == 0.0f,
            "An unavailable fuel request changed the engine.");
    }

    private void TestMhdShield()
    {
        MHDShieldSystem shield = new()
        {
            MaximumShieldStrength = 20.0f,
            EnergyCostPerDamage = 0.5f
        };
        AddChild(shield);
        Assert(shield.TryActivate(), "Shield did not activate.");
        Assert(shield.TryAbsorb(
                100.0f,
                5.0f,
                out float remainingDamage,
                out float energyConsumed),
            "Shield did not absorb damage with sufficient energy.");
        AssertEqual(90.0f, remainingDamage, "Damage that passed through the shield");
        AssertEqual(5.0f, energyConsumed, "Energy consumed by the shield");
        AssertEqual(10.0f, shield.CurrentShieldStrength, "Remaining shield integrity");

        Assert(!shield.TryAbsorb(
                10.0f,
                0.0f,
                out float noEnergyDamage,
                out float noEnergyConsumed),
            "Shield absorbed damage without energy.");
        AssertEqual(10.0f, noEnergyDamage, "Damage without shield energy");
        AssertEqual(0.0f, noEnergyConsumed, "Energy without shield energy");
    }

    private void TestAegisIntegration()
    {
        PackedScene aegisScene = GD.Load<PackedScene>("res://Scenes/Entities/Aegis.tscn")
            ?? throw new InvalidOperationException("A.E.G.I.S. test scene could not be loaded.");
        Node instance = aegisScene.Instantiate();
        if (instance is not AegisController aegis)
        {
            instance.Free();
            throw new InvalidOperationException("A.E.G.I.S. scene has the wrong root controller.");
        }

        AddChild(aegis);
        Assert(aegis.TryActivateMhdShield(), "A.E.G.I.S. could not activate its MHD shield.");
        aegis.ApplyDamage(50.0f);
        AssertEqual(500.0f, aegis.CurrentHp, "A.E.G.I.S. health after shield absorption");
        AssertEqual(95.0f, aegis.Energy, "A.E.G.I.S. energy after shield absorption");

        AssertEqual(1.0f, aegis.RefuelAntimatter(1.0f), "A.E.G.I.S. antimatter refueling");
        Assert(aegis.TryGenerateEnergyFromAntimatter(1.0f),
            "A.E.G.I.S. failed to convert available antimatter.");
        AssertEqual(
            95.0f + AntimatterEngineSystem.EnergyUnitsPerAntimatterGram,
            aegis.Energy,
            "A.E.G.I.S. energy after antimatter conversion");
    }

    private void TestNegentropyStf()
    {
        EquipmentItem armor = new()
        {
            ItemId = "test_stf",
            Name = "Test STF",
            StfSolidificationThreshold = 0.3f,
            StfDamageMitigation = 0.5f,
            StfDurationSeconds = 3.0f
        };
        Assert(armor.TryActivateStf(50.0f, 100.0f, 20.0f),
            "STF did not activate on the downward health threshold crossing.");
        Assert(armor.IsStfSolidified, "Equipment did not reflect STF activation.");
        Assert(!armor.TryActivateStf(20.0f, 100.0f, 10.0f),
            "STF retriggered without resetting above its threshold.");
        armor.AdvanceTime(3.0f);
        Assert(!armor.IsStfSolidified, "STF did not expire.");
        Assert(armor.TryActivateStf(50.0f, 100.0f, 20.0f),
            "STF did not rearm after health recovered above its threshold.");
    }

    private void TestZeroPointEnergy()
    {
        ZeroPointEnergySystem source = new()
        {
            IsEnabled = false,
            EnergyUnitsPerSecond = 10.0f
        };
        AddChild(source);
        AssertEqual(0.0f, source.GenerateEnergy(2.0f, 100.0f), "Disabled source output");
        source.IsEnabled = true;
        AssertEqual(5.0f, source.GenerateEnergy(2.0f, 5.0f), "Capacity-limited source output");
        AssertEqual(0.0f, source.GenerateEnergy(2.0f, 0.0f), "Full energy store output");
    }

    private void PrepareKleinBreachTest()
    {
        Node3D exitAnchor = new()
        {
            Name = "KleinExit",
            Position = new Vector3(10.0f, 0.0f, 0.0f)
        };
        AddChild(exitAnchor);

        _kleinBreach = new KleinSpaceBreachSystem
        {
            Name = "KleinBreach",
            ExitAnchorPath = new NodePath("../KleinExit"),
            ValidationShape = new CapsuleShape3D { Radius = 0.5f, Height = 2.0f }
        };
        AddChild(_kleinBreach);
        _kleinBreach.OpenBreach();

        _teleportActor = new CharacterBody3D();
        _teleportActor.AddChild(new CollisionShape3D
        {
            Name = "CollisionShape3D",
            Shape = new CapsuleShape3D { Radius = 0.5f, Height = 2.0f }
        });
        AddChild(_teleportActor);

        StaticBody3D obstruction = new() { Position = exitAnchor.Position };
        obstruction.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(2.0f, 3.0f, 2.0f) }
        });
        AddChild(obstruction);
    }

    private void TestBlockedKleinDestination()
    {
        if (_kleinBreach is null || _teleportActor is null)
            throw new InvalidOperationException("Klein test fixtures were not created.");

        Assert(!_kleinBreach.TryTeleport(_teleportActor),
            "Klein breach teleported an actor into an obstructed destination.");
        AssertEqual(Vector3.Zero, _teleportActor.GlobalPosition, "Actor position after rejected teleport");
    }

    private void TestUnconfiguredKleinDestination()
    {
        if (_kleinBreach is null || _teleportActor is null)
            throw new InvalidOperationException("Klein test fixtures were not created.");

        _kleinBreach.ValidationShape = null;
        Assert(!_kleinBreach.TryTeleport(_teleportActor),
            "Klein breach allowed teleport without a destination validation shape.");
        Assert(_kleinBreach.IsBreachActive,
            "A rejected teleport unexpectedly closed the active breach.");
        _kleinBreach.CloseBreach();
        Assert(!_kleinBreach.IsBreachActive, "Klein breach did not close.");
    }

    private void RunTest(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            GD.Print($"PASS: {name}");
        }
        catch (Exception exception)
        {
            _failed++;
            GD.PushError($"FAIL: {name}: {exception.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void AssertEqual(float expected, float actual, string description)
    {
        if (!Mathf.IsEqualApprox(expected, actual))
            throw new InvalidOperationException($"{description}: expected {expected}, got {actual}.");
    }

    private static void AssertEqual(Vector3 expected, Vector3 actual, string description)
    {
        if (!expected.IsEqualApprox(actual))
            throw new InvalidOperationException($"{description}: expected {expected}, got {actual}.");
    }
}
