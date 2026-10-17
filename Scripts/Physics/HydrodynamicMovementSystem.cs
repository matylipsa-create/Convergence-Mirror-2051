using System;
using Godot;

namespace ConquerOfDarkness.Physics;

[GlobalClass]
public partial class HydrodynamicMovementSystem : Node
{
    [Export(PropertyHint.Range, "0,2000,0.1")]
    public float MediumDensity { get; set; }

    [Export(PropertyHint.Range, "0,5,0.01")]
    public float DragCoefficient { get; set; } = 0.5f;

    [Export(PropertyHint.Range, "0,100,0.1")]
    public float CrossSectionArea { get; set; } = 2.0f;

    [Export(PropertyHint.Range, "0.1,100000,0.1")]
    public float MassKilograms { get; set; } = 1000.0f;

    [Export(PropertyHint.Range, "0,100000000,1")]
    public float MaximumThrustNewtons { get; set; } = 1000000.0f;

    public Vector3 ApplyDrag(Vector3 currentVelocity, Vector3 thrustForce, float deltaSeconds)
    {
        ValidateConfiguration();
        ValidateVector(currentVelocity, nameof(currentVelocity));
        ValidateVector(thrustForce, nameof(thrustForce));
        if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
        if (deltaSeconds == 0.0f)
            return currentVelocity;

        float speedSquared = currentVelocity.LengthSquared();
        Vector3 dragDelta = Vector3.Zero;
        if (speedSquared > 0.0001f && MediumDensity > 0.0f &&
            DragCoefficient > 0.0f && CrossSectionArea > 0.0f)
        {
            float dragScale = 0.5f * MediumDensity * DragCoefficient *
                CrossSectionArea * Mathf.Sqrt(speedSquared) * deltaSeconds / MassKilograms;
            dragDelta = -currentVelocity * dragScale;

            float dragDeltaLength = dragDelta.Length();
            float speed = Mathf.Sqrt(speedSquared);
            if (dragDeltaLength > speed)
                dragDelta *= speed / dragDeltaLength;
        }

        return currentVelocity +
            (thrustForce / MassKilograms) * deltaSeconds +
            dragDelta;
    }

    public Vector3 MoveTowardVelocity(
        Vector3 currentVelocity,
        Vector3 targetVelocity,
        float deltaSeconds)
    {
        ValidateVector(targetVelocity, nameof(targetVelocity));
        if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds));
        if (deltaSeconds == 0.0f)
            return currentVelocity;

        Vector3 requestedThrust =
            (targetVelocity - currentVelocity) * (MassKilograms / deltaSeconds);
        float requestedThrustLength = requestedThrust.Length();
        if (requestedThrustLength > MaximumThrustNewtons && requestedThrustLength > 0.0f)
            requestedThrust *= MaximumThrustNewtons / requestedThrustLength;

        return ApplyDrag(currentVelocity, requestedThrust, deltaSeconds);
    }

    private void ValidateConfiguration()
    {
        if (!float.IsFinite(MediumDensity) || MediumDensity < 0.0f ||
            !float.IsFinite(DragCoefficient) || DragCoefficient < 0.0f ||
            !float.IsFinite(CrossSectionArea) || CrossSectionArea < 0.0f ||
            !float.IsFinite(MassKilograms) || MassKilograms <= 0.0f ||
            !float.IsFinite(MaximumThrustNewtons) || MaximumThrustNewtons < 0.0f)
        {
            throw new InvalidOperationException(
                $"{nameof(HydrodynamicMovementSystem)} has invalid physical parameters.");
        }
    }

    private static void ValidateVector(Vector3 value, string parameterName)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new ArgumentOutOfRangeException(parameterName, "Vector components must be finite.");
    }
}
