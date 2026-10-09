using System;
using Godot;

namespace ConquerOfDarkness;

public partial class IKChainTestRunner : Node
{
    private int _failures;
    private IKChain? _threeSegmentChain;
    private IKChain? _laggedChain;
    private StaticBody3D? _obstacle;
    private int _waitFrames;

    public override void _Ready()
    {
        _obstacle = new StaticBody3D { CollisionLayer = 1, CollisionMask = 0 };
        _obstacle.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(0.25f, 2.0f, 2.0f) },
            Position = new Vector3(0.5f, 0.0f, 0.0f)
        });
        AddChild(_obstacle);

        _threeSegmentChain = new IKChain
        {
            Name = "ThreeSegmentChain",
            SegmentCount = 3,
            SegmentLength = 0.5f,
            CollisionMask = 0
        };
        AddChild(_threeSegmentChain);

        _laggedChain = new IKChain
        {
            Name = "LaggedEightSegmentChain",
            SegmentCount = 8,
            SegmentLength = 0.25f,
            CollisionMask = 1,
            CollisionClearance = 0.1f
        };
        _laggedChain.Position = new Vector3(0.0f, 0.0f, 0.5f);
        AddChild(_laggedChain);
    }

    public override void _PhysicsProcess(double delta)
    {
        _waitFrames++;
        if (_waitFrames < 2 || _threeSegmentChain is null || _laggedChain is null || _obstacle is null)
            return;

        try
        {
            TestThreeSegmentsReachTarget();
            TestEightSegmentsLagTarget();
            TestChainDoesNotCrossObstacle();
        }
        catch (Exception exception)
        {
            _failures++;
            GD.PushError($"IK chain test failed: {exception.Message}");
        }

        GD.Print($"IK chain tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases=3.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestThreeSegmentsReachTarget()
    {
        Vector3 target = new(0.0f, 0.6f, -0.3f);
        _threeSegmentChain!.FollowTarget(target, 0.0f);
        Assert(_threeSegmentChain.JointCount == 4, "Three segments must expose four joints.");
        Assert(
            _threeSegmentChain.GetJointGlobalPosition(3).DistanceTo(target) < 0.03f,
            "Three-segment golden-spiral chain did not reach its target.");
    }

    private void TestEightSegmentsLagTarget()
    {
        Vector3 target = new(1.0f, 0.0f, -1.0f);
        Vector3 before = _laggedChain!.GetJointGlobalPosition(8);
        _laggedChain.FollowTarget(target, 0.1f);
        Vector3 after = _laggedChain.GetJointGlobalPosition(8);
        Assert(_laggedChain.JointCount == 9, "Eight segments must expose nine joints.");
        Assert(after.DistanceTo(before) > 0.0f, "Lagged chain did not respond to the target.");
        Assert(after.DistanceTo(target) > 0.01f, "Lagged chain unexpectedly snapped to target.");
    }

    private void TestChainDoesNotCrossObstacle()
    {
        Vector3 target = new(1.0f, 0.0f, 0.5f);
        _laggedChain!.FollowTarget(target, 100.0f);
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
            _laggedChain.GetJointGlobalPosition(0),
            _laggedChain.GetJointGlobalPosition(_laggedChain.JointCount - 1),
            1);
        bool crossed = false;
        World3D world = _laggedChain.GetWorld3D();
        for (int index = 1; index < _laggedChain.JointCount; index++)
        {
            query.From = _laggedChain.GetJointGlobalPosition(index - 1);
            query.To = _laggedChain.GetJointGlobalPosition(index);
            crossed |= world.DirectSpaceState.IntersectRay(query).Count > 0;
        }

        Assert(!crossed, "A chain segment crosses the test obstacle.");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
