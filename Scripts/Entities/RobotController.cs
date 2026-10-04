using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class RobotController : MobileEntityController
{
    protected override Vector3 GetDesiredDirection()
    {
        if (Target is null)
        {
            return Vector3.Zero;
        }

        Vector3 offset = Target.GlobalPosition - GlobalPosition;
        bool isFlying = Profile?.UsesGroundGravity == false;
        if (!isFlying)
        {
            offset.Y = 0.0f;
        }

        TargetDistanceSquared = offset.LengthSquared();
        if (TargetDistanceSquared <= 0.000001f)
        {
            return Vector3.Zero;
        }

        Vector3 towardTarget = offset / Mathf.Sqrt(TargetDistanceSquared);
        RobotBehavior behavior = Profile?.Behavior ?? RobotBehavior.Pursue;
        float minimumDistance = Mathf.Max(StoppingDistance, SeparationDistance);

        switch (behavior)
        {
            case RobotBehavior.KeepDistance:
                return TargetDistanceSquared < minimumDistance * minimumDistance
                    ? -towardTarget
                    : Vector3.Zero;

            case RobotBehavior.Strafe:
                Vector3 lateral = new(-towardTarget.Z, 0.0f, towardTarget.X);
                float bias = Profile?.LateralBias ?? 0.5f;
                if (TargetDistanceSquared < minimumDistance * minimumDistance)
                {
                    return (-towardTarget + lateral * bias).Normalized();
                }

                return (towardTarget * 0.35f + lateral * bias).Normalized();

            case RobotBehavior.Charge:
                return towardTarget;

            default:
                return TargetDistanceSquared > minimumDistance * minimumDistance
                    ? towardTarget
                    : Vector3.Zero;
        }
    }
}
