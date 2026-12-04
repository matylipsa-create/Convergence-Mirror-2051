using System;
using Godot;

namespace Convergence.Combat;

public enum SteeringMode : byte
{
    Approach,
    Strafe,
    Flank,
    Evasive
}

public readonly record struct SteeringNeighbor(Vector3 Position, int StableId);

public static class DeterministicSteering
{
    public const int MaximumNeighborCount = 13;

    private const float EpsilonSquared = 0.000001f;
    private const float SeparationRadius = 3.0f;
    private const float SeparationWeight = 0.35f;

    public static Vector3 CalculateDesiredDirection(
        Vector3 agentPosition,
        Vector3 targetPosition,
        ReadOnlySpan<SteeringNeighbor> neighbors,
        int agentStableId,
        SteeringMode mode,
        float orbitSign,
        bool groupBiasHigh = false)
    {
        Vector3 towardTarget = NormalizePlanar(targetPosition - agentPosition, Vector3.Zero);
        if (towardTarget == Vector3.Zero)
            return Vector3.Zero;

        float sign = orbitSign < 0.0f ? -1.0f : 1.0f;
        Vector3 tangent = new Vector3(-towardTarget.Z, 0.0f, towardTarget.X) * sign;
        Vector3 tacticalDirection = mode switch
        {
            SteeringMode.Approach => towardTarget,
            SteeringMode.Strafe => towardTarget * 0.7f + tangent * 0.3f,
            SteeringMode.Flank => towardTarget * 0.4f + tangent * 0.6f,
            SteeringMode.Evasive => -towardTarget * 0.55f + tangent * 0.9f,
            _ => towardTarget
        };
        Vector3 separation = CalculateSeparationDirection(
            agentPosition,
            neighbors,
            agentStableId);
        Vector3 cohesion = groupBiasHigh
            ? CalculateCohesionDirection(agentPosition, neighbors)
            : Vector3.Zero;
        return NormalizePlanar(
            tacticalDirection + separation * SeparationWeight + cohesion * 0.25f,
            tacticalDirection);
    }

    public static Vector3 CalculateSeparationDirection(
        Vector3 agentPosition,
        ReadOnlySpan<SteeringNeighbor> neighbors,
        int agentStableId)
    {
        if (!IsFinite(agentPosition))
            return Vector3.Zero;

        float separationRadiusSquared = SeparationRadius * SeparationRadius;
        Vector3 separation = Vector3.Zero;
        for (int index = 0; index < neighbors.Length; index++)
        {
            SteeringNeighbor neighbor = neighbors[index];
            if (!IsFinite(neighbor.Position))
                continue;

            Vector3 offset = agentPosition - neighbor.Position;
            offset.Y = 0.0f;
            float distanceSquared = offset.LengthSquared();
            if (!float.IsFinite(distanceSquared) || distanceSquared > separationRadiusSquared)
                continue;

            if (distanceSquared <= EpsilonSquared)
            {
                separation += GetCoincidentDirection(agentStableId, neighbor.StableId);
                continue;
            }

            float distance = Mathf.Sqrt(distanceSquared);
            float strength = 1.0f - distance / SeparationRadius;
            separation += offset / distance * strength;
        }

        return NormalizePlanar(separation, Vector3.Zero);
    }

    public static Vector3 CalculateCohesionDirection(
        Vector3 agentPosition,
        ReadOnlySpan<SteeringNeighbor> neighbors)
    {
        if (!IsFinite(agentPosition))
            return Vector3.Zero;

        Vector3 center = Vector3.Zero;
        int count = 0;
        for (int index = 0; index < neighbors.Length; index++)
        {
            Vector3 position = neighbors[index].Position;
            if (!IsFinite(position) || agentPosition.DistanceSquaredTo(position) > 144.0f)
                continue;

            center += position;
            count++;
        }

        return count == 0
            ? Vector3.Zero
            : NormalizePlanar(center / count - agentPosition, Vector3.Zero);
    }

    public static Vector3 SmoothDirection(
        Vector3 currentDirection,
        Vector3 desiredDirection,
        float responsiveness,
        float deltaSeconds)
    {
        Vector3 desired = NormalizePlanar(desiredDirection, Vector3.Zero);
        if (desired == Vector3.Zero)
            return NormalizePlanar(currentDirection, Vector3.Zero);

        Vector3 current = NormalizePlanar(currentDirection, desired);
        if (!float.IsFinite(responsiveness) || responsiveness <= 0.0f ||
            !float.IsFinite(deltaSeconds) || deltaSeconds <= 0.0f)
        {
            return current;
        }

        float blend = 1.0f - Mathf.Exp(-responsiveness * deltaSeconds);
        return NormalizePlanar(current.Lerp(desired, blend), desired);
    }

    public static Vector3 NormalizePlanar(Vector3 value, Vector3 fallback)
    {
        value.Y = 0.0f;
        float lengthSquared = value.LengthSquared();
        if (IsFinite(value) && float.IsFinite(lengthSquared) && lengthSquared > EpsilonSquared)
            return value / Mathf.Sqrt(lengthSquared);

        fallback.Y = 0.0f;
        float fallbackLengthSquared = fallback.LengthSquared();
        if (!IsFinite(fallback) ||
            !float.IsFinite(fallbackLengthSquared) ||
            fallbackLengthSquared <= EpsilonSquared)
        {
            return Vector3.Zero;
        }

        return fallback / Mathf.Sqrt(fallbackLengthSquared);
    }

    private static Vector3 GetCoincidentDirection(int agentStableId, int neighborStableId)
    {
        int lowId = Math.Min(agentStableId, neighborStableId);
        int highId = Math.Max(agentStableId, neighborStableId);
        uint hash = unchecked((uint)lowId * 397u ^ (uint)highId * 7919u);
        Vector3 direction = (hash & 7u) switch
        {
            0u => Vector3.Right,
            1u => new Vector3(1.0f, 0.0f, 1.0f),
            2u => Vector3.Back,
            3u => new Vector3(-1.0f, 0.0f, 1.0f),
            4u => Vector3.Left,
            5u => new Vector3(-1.0f, 0.0f, -1.0f),
            6u => Vector3.Forward,
            _ => new Vector3(1.0f, 0.0f, -1.0f)
        };
        if (agentStableId > neighborStableId)
            direction = -direction;
        return NormalizePlanar(direction, Vector3.Right);
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) &&
        float.IsFinite(value.Y) &&
        float.IsFinite(value.Z);
}
