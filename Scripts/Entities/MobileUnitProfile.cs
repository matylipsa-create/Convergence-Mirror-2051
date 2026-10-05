using Godot;

namespace ConquerOfDarkness;

public enum MobileUnitKind
{
    ArmoredCar,
    MutantTruck,
    AgileBike,
    FlyingVehicle,
    GuardianRobot,
    ExplosiveRobot,
    HeavyAssaultRobot,
    SupportDrone
}

public enum RobotBehavior
{
    Pursue,
    KeepDistance,
    Strafe,
    Charge
}

[GlobalClass]
public partial class MobileUnitProfile : Resource
{
    [Export]
    public MobileUnitKind Kind { get; set; }

    [Export]
    public float MaxHealth { get; set; } = 100.0f;

    [Export]
    public float MoveSpeed { get; set; } = 5.0f;

    [Export]
    public float Acceleration { get; set; } = 8.0f;

    [Export]
    public float StoppingDistance { get; set; } = 2.0f;

    [Export]
    public float PerceptionInterval { get; set; } = 0.2f;

    [Export]
    public float SeparationDistance { get; set; } = 1.5f;

    [Export]
    public float AttackRange { get; set; } = 3.0f;

    [Export]
    public float AttackDamage { get; set; } = 10.0f;

    [Export]
    public float AttackCooldown { get; set; } = 1.0f;

    [Export]
    public float LateralBias { get; set; }

    [Export]
    public bool UsesGroundGravity { get; set; } = true;

    [Export]
    public RobotBehavior Behavior { get; set; } = RobotBehavior.Pursue;
}
