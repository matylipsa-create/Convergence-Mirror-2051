using System;
using ConquerOfDarkness;
using Convergence.Binders;
using Convergence.Combat;
using Godot;

namespace ConquerOfDarkness.Tests;

public partial class DeterministicSteeringTestRunner : Node
{
    public override void _Ready()
    {
        try
        {
            TestApproachAndFlankDirections();
            TestSeparationAndCoincidentAgents();
            TestEvasionAndCombatBranchMapping();
            TestNormalizationAndSmoothing();
            GD.Print("DETERMINISTIC_STEERING_TEST_RESULT=PASS");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"DETERMINISTIC_STEERING_TEST_RESULT=FAIL {exception.Message}");
            GetTree().Quit(1);
        }
    }

    private static void TestApproachAndFlankDirections()
    {
        Vector3 position = Vector3.Zero;
        Vector3 target = Vector3.Forward * 10.0f;
        ReadOnlySpan<SteeringNeighbor> noNeighbors = ReadOnlySpan<SteeringNeighbor>.Empty;

        Vector3 approach = DeterministicSteering.CalculateDesiredDirection(
            position, target, noNeighbors, 1, SteeringMode.Approach, 1.0f);
        AssertDirection(approach, Vector3.Forward, "Approach direction");

        Vector3 flank = DeterministicSteering.CalculateDesiredDirection(
            position, target, noNeighbors, 1, SteeringMode.Flank, 1.0f);
        Assert(IsFinite(flank) && Mathf.IsEqualApprox(flank.Length(), 1.0f), "Flank must be finite and normalized.");
        Assert(flank.X > 0.0f && flank.Z < 0.0f, "Flank must combine approach and tangent.");
    }

    private static void TestSeparationAndCoincidentAgents()
    {
        SteeringNeighbor[] neighbors = { new(Vector3.Left, 2) };
        Vector3 separation = DeterministicSteering.CalculateSeparationDirection(
            Vector3.Zero,
            neighbors,
            agentStableId: 1);
        AssertDirection(separation, Vector3.Right, "Separation direction");
        Assert(
            DeterministicSteering.CalculateSeparationDirection(
                Vector3.Zero,
                new[] { new SteeringNeighbor(Vector3.Back * 3.0f, 2) },
                agentStableId: 1) == Vector3.Zero,
            "Separation must taper to zero at its radius boundary.");
        Assert(
            DeterministicSteering.CalculateCohesionDirection(
                Vector3.Zero,
                new[] { new SteeringNeighbor(Vector3.Back, 2) }) == Vector3.Back,
            "Cohesion must point toward nearby swarm members.");

        SteeringNeighbor[] overlapping = { new(Vector3.Zero, 2) };
        Vector3 first = DeterministicSteering.CalculateSeparationDirection(
            Vector3.Zero,
            overlapping,
            agentStableId: 1);
        Vector3 repeat = DeterministicSteering.CalculateSeparationDirection(
            Vector3.Zero,
            overlapping,
            agentStableId: 1);
        Vector3 opposite = DeterministicSteering.CalculateSeparationDirection(
            Vector3.Zero,
            new[] { new SteeringNeighbor(Vector3.Zero, 1) },
            agentStableId: 2);
        Assert(IsFinite(first), "Coincident agents must not produce NaN.");
        AssertDirection(first, repeat, "Coincident-agent resolution must be reproducible.");
        AssertDirection(first, -opposite, "Coincident agents must separate in opposite directions.");

        Vector3 steered = DeterministicSteering.CalculateDesiredDirection(
            Vector3.Zero,
            Vector3.Forward,
            neighbors,
            agentStableId: 1,
            mode: SteeringMode.Approach,
            orbitSign: 1.0f);
        Assert(steered.X > 0.0f, "Separation must steer away from a nearby neighbor.");
    }

    private static void TestEvasionAndCombatBranchMapping()
    {
        Vector3 towardTarget = Vector3.Forward;
        Vector3 evade = DeterministicSteering.CalculateDesiredDirection(
            Vector3.Zero,
            towardTarget * 10.0f,
            ReadOnlySpan<SteeringNeighbor>.Empty,
            7,
            SteeringMode.Evasive,
            -1.0f);
        Assert(evade.Dot(towardTarget) < 0.0f, "Evasive steering must move away from the target.");
        Assert(
            EnemyController.ResolveSteeringMode(CombatPatternBranch.D, false, false) ==
                SteeringMode.Flank,
            "Branch D must use flank steering.");
        Assert(
            EnemyController.ResolveSteeringMode(CombatPatternBranch.F, true, false) ==
                SteeringMode.Evasive,
            "A pending branch-F feint must use evasive steering.");
        Assert(
            EnemyController.ResolveSteeringMode(CombatPatternBranch.C, false, false) ==
                SteeringMode.Approach,
            "Branch C must use approach steering.");
    }

    private static void TestNormalizationAndSmoothing()
    {
        Vector3 zero = DeterministicSteering.NormalizePlanar(Vector3.Zero, Vector3.Zero);
        Assert(zero == Vector3.Zero, "A zero vector must safely normalize to zero.");
        Assert(
            DeterministicSteering.CalculateDesiredDirection(
                Vector3.Zero,
                Vector3.Zero,
                ReadOnlySpan<SteeringNeighbor>.Empty,
                1,
                SteeringMode.Approach,
                1.0f) == Vector3.Zero,
            "An agent already at its target must not produce an unstable direction.");

        Vector3 fallback = DeterministicSteering.NormalizePlanar(
            new Vector3(float.NaN, 0.0f, float.PositiveInfinity),
            Vector3.Forward);
        AssertDirection(fallback, Vector3.Forward, "Non-finite input fallback");

        Vector3 smoothed = DeterministicSteering.SmoothDirection(
            Vector3.Right,
            Vector3.Left,
            responsiveness: 10.0f,
            deltaSeconds: 1.0f / 60.0f);
        Vector3 repeated = DeterministicSteering.SmoothDirection(
            Vector3.Right,
            Vector3.Left,
            responsiveness: 10.0f,
            deltaSeconds: 1.0f / 60.0f);
        Assert(IsFinite(smoothed) && Mathf.IsEqualApprox(smoothed.Length(), 1.0f), "Smoothed direction must remain normalized.");
        Assert(smoothed.X > 0.0f, "Smoothing must avoid an instantaneous direction reversal.");
        AssertDirection(smoothed, repeated, "Smoothing must be deterministic.");
    }

    private static void AssertDirection(Vector3 actual, Vector3 expected, string label)
    {
        Assert(
            actual.DistanceSquaredTo(expected) <= 0.0001f,
            $"{label} was {actual}, expected {expected}.");
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
