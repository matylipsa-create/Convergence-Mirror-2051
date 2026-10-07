using System;
using Godot;

namespace ConquerOfDarkness;

public partial class PredatorBehaviorTestRunner : Node
{
    private int _failures;
    private PredatorBehaviorController? _tiger;

    public override void _Ready()
    {
        VerifyPredatorProfile(
            nameof(PredatorTier.Wolf),
            expectedSpeed: 6.5f,
            expectedInterval: 1.5f);
        VerifyPredatorProfile(
            nameof(PredatorTier.Raptor),
            expectedSpeed: 8.0f,
            expectedInterval: 0.08f);
        VerifyPredatorProfile(
            nameof(PredatorTier.Hyena),
            expectedSpeed: 5.5f,
            expectedInterval: 1.0f);

        _tiger = new PredatorBehaviorController
        {
            Name = "TigerProbe",
            BehaviorTier = nameof(PredatorTier.Tiger)
        };
        AddChild(_tiger);
        _tiger.InitializeBehaviorForTier();
        AssertRange(_tiger.GetAttackIntervalSeconds(), 20.0f, 40.0f, "tiger attack interval");
        _tiger.BeginRetreat(0.1f);
        Assert(_tiger.IsRetreating, "Tiger did not enter retreat state.");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_tiger is null || _tiger.IsRetreating)
            return;

        Assert(!_tiger.IsRetreating, "Tiger did not exit retreat state.");
        Assert(
            _tiger.GetPackAttackerIndex(0) == 0 &&
            _tiger.GetPackAttackerIndex(1) == 1 &&
            _tiger.GetPackAttackerIndex(3) == 3 &&
            _tiger.GetPackAttackerIndex(4) == 0,
            "Wolf pack attack alternation is incorrect.");

        Node3D healthy = new() { Name = "HealthyTarget" };
        Node3D wounded = new() { Name = "WoundedTarget" };
        AddChild(healthy);
        AddChild(wounded);
        Node3D? selected = PredatorBehaviorController.SelectWoundedTarget(
            [(healthy, 0.9f), (wounded, 0.2f)]);
        Assert(ReferenceEquals(selected, wounded), "Hyena target selection did not prioritize the wounded target.");

        GD.Print($"Predator behavior tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases=5.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void VerifyPredatorProfile(string tier, float expectedSpeed, float expectedInterval)
    {
        var predator = new PredatorBehaviorController { BehaviorTier = tier };
        AddChild(predator);
        predator.InitializeBehaviorForTier();
        Assert(
            Mathf.IsEqualApprox(predator.BaseMovementSpeed, expectedSpeed),
            $"{tier} movement speed mismatch.");
        Assert(
            Mathf.IsEqualApprox(predator.GetAttackIntervalSeconds(), expectedInterval),
            $"{tier} attack interval mismatch.");

        if (tier == nameof(PredatorTier.Wolf) && predator.PackSize != 4)
            Assert(false, "Wolf pack size must be four.");
        if (tier == nameof(PredatorTier.Raptor) && predator.GetBurstCount() != 3)
            Assert(false, "Raptor burst count must be three.");
        if (tier == nameof(PredatorTier.Hyena) && !predator.ShouldPrioritizeWoundedTargets())
            Assert(false, "Hyena should prioritize wounded targets.");
    }

    private void AssertRange(float value, float minimum, float maximum, string description)
    {
        if (value < minimum || value > maximum)
            Assert(false, $"{description} out of range: {value}.");
    }

    private void Assert(bool condition, string message)
    {
        if (condition)
            return;

        _failures++;
        GD.PushError(message);
    }
}
