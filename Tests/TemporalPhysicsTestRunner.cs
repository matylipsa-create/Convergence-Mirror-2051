using System;
using Godot;

namespace ConquerOfDarkness;

public partial class TemporalPhysicsTestRunner : Node
{
    private int _failures;
    private int _movementFrames;
    private bool _ran;
    private MobileEntityController? _inside;
    private MobileEntityController? _outside;
    private Vector3 _insideStart;
    private Vector3 _outsideStart;

    public override void _Ready()
    {
        TemporalScaleState.Scale = 1.0f;
        TemporalField field = new()
        {
            Name = "TestTemporalField",
            AffectedTimeScale = 0.5f,
            CollisionLayer = 1,
            CollisionMask = 0
        };
        SphereShape3D shape = new() { Radius = 10.0f };
        field.AddChild(new CollisionShape3D { Shape = shape });
        AddChild(field);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_ran)
        {
            _ran = true;
            RunTest("Field scale 0.5 applies inside its volume", TestFieldHalfSpeed);
            RunTest("Global scale 2.0 applies outside temporal fields", TestGlobalDoubleSpeed);
            RunTest("Global and field scales multiply to 0.25", TestCombinedScales);
            RunTest("Final time scale clamps to 0.1", TestMinimumClamp);
            PreparePerEntityMovement();
            return;
        }

        _movementFrames++;
        if (_movementFrames < 2)
        {
            return;
        }

        RunTest(
            "Only the inside entity is slowed and moves at half speed",
            VerifyPerEntityMovement);
        TemporalScaleState.Scale = 1.0f;
        GD.Print($"Temporal physics tests: {5 - _failures}/5 passed.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestFieldHalfSpeed()
    {
        TemporalScaleState.Scale = 1.0f;
        AssertEqual(
            0.5f,
            TemporalScaleState.GetEffectiveTimeScale(Vector3.Zero),
            "Effective scale inside the temporal field");
    }

    private void TestGlobalDoubleSpeed()
    {
        TemporalScaleState.Scale = 2.0f;
        AssertEqual(
            2.0f,
            TemporalScaleState.GetEffectiveTimeScale(new Vector3(20.0f, 0.0f, 0.0f)),
            "Effective global scale outside the temporal field");
    }

    private void TestCombinedScales()
    {
        TemporalScaleState.Scale = 0.5f;
        AssertEqual(
            0.25f,
            TemporalScaleState.GetEffectiveTimeScale(Vector3.Zero),
            "Combined global and temporal-field scale");
    }

    private void TestMinimumClamp()
    {
        TemporalScaleState.Scale = 0.01f;
        AssertEqual(
            0.1f,
            TemporalScaleState.GetEffectiveTimeScale(new Vector3(20.0f, 0.0f, 0.0f)),
            "Clamped effective scale");
    }

    private void PreparePerEntityMovement()
    {
        TemporalScaleState.Scale = 1.0f;
        MobileUnitProfile profile = new()
        {
            UsesGroundGravity = false,
            Acceleration = 0.0f,
            MoveSpeed = 0.0f,
            StoppingDistance = 0.0f,
            SeparationDistance = 0.0f,
            AttackRange = 0.0f
        };
        _inside = new MobileEntityController
        {
            Name = "Inside",
            Profile = profile,
            Position = Vector3.Zero,
            Velocity = Vector3.Right
        };
        _outside = new MobileEntityController
        {
            Name = "Outside",
            Profile = profile,
            Position = new Vector3(20.0f, 0.0f, 0.0f),
            Velocity = Vector3.Right
        };
        AddChild(_inside);
        AddChild(_outside);

        _insideStart = _inside.GlobalPosition;
        _outsideStart = _outside.GlobalPosition;
    }

    private void VerifyPerEntityMovement()
    {
        if (_inside is null || _outside is null)
        {
            throw new InvalidOperationException("Movement probes were not created.");
        }

        AssertEqual(0.5f, _inside.TimeScale, "Entity inside the field");
        AssertEqual(1.0f, _outside.TimeScale, "Entity outside the field");
        float insideDistance = _inside.GlobalPosition.DistanceTo(_insideStart);
        float outsideDistance = _outside.GlobalPosition.DistanceTo(_outsideStart);
        Assert(insideDistance > 0.0f, "The inside entity did not move.");
        Assert(outsideDistance > 0.0f, "The outside entity did not move.");
        AssertEqual(
            0.5f,
            insideDistance / outsideDistance,
            "Inside-to-outside displacement ratio");
    }

    private void RunTest(string name, Action test)
    {
        try
        {
            test();
            GD.Print($"PASS: {name}");
        }
        catch (Exception exception)
        {
            _failures++;
            GD.PushError($"FAIL: {name}: {exception.Message}");
        }
    }

    private static void AssertEqual(float expected, float actual, string description)
    {
        if (Mathf.Abs(expected - actual) > 0.0001f)
        {
            throw new InvalidOperationException(
                $"{description}: expected {expected}, got {actual}.");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
