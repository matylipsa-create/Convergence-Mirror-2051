using System;
using Godot;

namespace Sinerys.Combat;

[GlobalClass]
public partial class PilotController : CharacterBody3D, ConquerOfDarkness.IDamageReceiver
{
    private const string GravitySetting = "physics/3d/default_gravity";

    [Export(PropertyHint.Range, "0.1,40,0.1")]
    public float RollerSpeed { get; private set; } = 14.0f;

    [Export(PropertyHint.Range, "0.1,100,0.1")]
    public float Acceleration { get; private set; } = 30.0f;

    [Export(PropertyHint.Range, "0.1,30,0.1")]
    public float JumpImpulse { get; private set; } = 8.0f;

    [Export(PropertyHint.Range, "0.1,30,0.1")]
    public float JetpackImpulse { get; private set; } = 14.0f;

    [Export(PropertyHint.Range, "1,300,1")]
    public float MaxFuel { get; private set; } = 100.0f;

    [Export(PropertyHint.Range, "0.1,200,0.1")]
    public float FuelConsumptionPerSecond { get; private set; } = 30.0f;

    [Export(PropertyHint.Range, "0.1,200,0.1")]
    public float FuelRechargePerSecond { get; private set; } = 50.0f;

    [Export]
    public bool HasAntiradModule { get; private set; } = true;

    [Export]
    public NodePath JetpackLeftPath { get; set; } = new("VisualRoot/JetpackLeft");

    [Export]
    public NodePath JetpackRightPath { get; set; } = new("VisualRoot/JetpackRight");

    [Export(PropertyHint.Range, "1,1000,1")]
    public float MaxHealth { get; private set; } = 100.0f;

    [Signal]
    public delegate void HealthChangedEventHandler(float currentHealth, float maximumHealth);

    [Signal]
    public delegate void FuelChangedEventHandler(float currentFuel, float maximumFuel);

    [Signal]
    public delegate void JetpackStateChangedEventHandler(bool active);

    private float _gravity;
    private float _currentFuel = 100.0f;
    private Vector3 _velocityVector;
    private Vector3 _directionVector;
    private bool _jetpackActive;
    private MeshInstance3D? _jetpackLeft;
    private MeshInstance3D? _jetpackRight;

    public float CurrentFuel => _currentFuel;
    public bool IsJetpackActive => _jetpackActive;
    public float CurrentHealth { get; private set; } = 100.0f;

    public override void _Ready()
    {
        if (!float.IsFinite(RollerSpeed) || RollerSpeed < 0.0f ||
            !float.IsFinite(Acceleration) || Acceleration < 0.0f ||
            !float.IsFinite(JumpImpulse) || JumpImpulse < 0.0f ||
            !float.IsFinite(JetpackImpulse) || JetpackImpulse < 0.0f ||
            !float.IsFinite(MaxFuel) || MaxFuel <= 0.0f ||
            !float.IsFinite(FuelConsumptionPerSecond) || FuelConsumptionPerSecond < 0.0f ||
            !float.IsFinite(FuelRechargePerSecond) || FuelRechargePerSecond < 0.0f ||
            !float.IsFinite(MaxHealth) || MaxHealth <= 0.0f ||
            !float.IsFinite(CurrentHealth))
        {
            throw new InvalidOperationException("Pilot movement values must be finite and non-negative.");
        }

        _currentFuel = Mathf.Clamp(_currentFuel, 0.0f, MaxFuel);
        CurrentHealth = Mathf.Clamp(CurrentHealth, 0.0f, MaxHealth);
        _gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        _jetpackLeft = GetNodeOrNull<MeshInstance3D>(JetpackLeftPath);
        _jetpackRight = GetNodeOrNull<MeshInstance3D>(JetpackRightPath);
        if (_jetpackLeft is null || _jetpackRight is null)
            GD.PushWarning($"{nameof(PilotController)} is missing one or both jetpack visual nodes.");
        AddToGroup("Player");
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = Mathf.Max(0.0f, (float)delta);
        _velocityVector = Velocity;

        if (!IsOnFloor())
            _velocityVector.Y -= _gravity * dt;
        else if (_velocityVector.Y < 0.0f)
            _velocityVector.Y = 0.0f;

        if (Input.IsActionJustPressed("jump") && IsOnFloor())
            _velocityVector.Y = JumpImpulse;

        bool jetpackActive = Input.IsActionPressed("jump") &&
            !IsOnFloor() &&
            _currentFuel > 0.0f;
        if (jetpackActive)
        {
            _velocityVector.Y += JetpackImpulse * dt;
            UpdateFuel(Mathf.Max(0.0f, _currentFuel - FuelConsumptionPerSecond * dt));
        }
        else if (IsOnFloor() && _currentFuel < MaxFuel)
        {
            UpdateFuel(Mathf.Min(MaxFuel, _currentFuel + FuelRechargePerSecond * dt));
        }

        if (_jetpackActive != jetpackActive)
        {
            _jetpackActive = jetpackActive;
            if (_jetpackLeft is not null)
                _jetpackLeft.Visible = _jetpackActive;
            if (_jetpackRight is not null)
                _jetpackRight.Visible = _jetpackActive;
            EmitSignal(SignalName.JetpackStateChanged, _jetpackActive);
        }

        Vector2 input = Input.GetVector(
            "move_left", "move_right", "move_forward", "move_back");
        _directionVector.X = input.X;
        _directionVector.Y = 0.0f;
        _directionVector.Z = input.Y;
        _directionVector = GlobalBasis * _directionVector;
        if (_directionVector.LengthSquared() > Mathf.Epsilon)
        {
            _directionVector = _directionVector.Normalized();
            _velocityVector.X = Mathf.MoveToward(
                _velocityVector.X, _directionVector.X * RollerSpeed, Acceleration * dt);
            _velocityVector.Z = Mathf.MoveToward(
                _velocityVector.Z, _directionVector.Z * RollerSpeed, Acceleration * dt);
            float targetYaw = Mathf.Atan2(-_directionVector.X, -_directionVector.Z);
            float turnWeight = 1.0f - Mathf.Exp(-10.0f * dt);
            Rotation = new Vector3(
                Rotation.X,
                Mathf.LerpAngle(Rotation.Y, targetYaw, turnWeight),
                Rotation.Z);
        }
        else
        {
            _velocityVector.X = Mathf.MoveToward(_velocityVector.X, 0.0f, Acceleration * dt);
            _velocityVector.Z = Mathf.MoveToward(_velocityVector.Z, 0.0f, Acceleration * dt);
        }

        Velocity = _velocityVector;
        MoveAndSlide();
    }

    public void ApplyDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
        if (CurrentHealth <= 0.0f || amount == 0.0f)
            return;

        CurrentHealth = Mathf.Max(0.0f, CurrentHealth - amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
        if (CurrentHealth <= 0.0f)
        {
            _jetpackActive = false;
            QueueFree();
        }
    }

    private void UpdateFuel(float fuel)
    {
        if (Mathf.IsEqualApprox(_currentFuel, fuel))
            return;

        _currentFuel = fuel;
        EmitSignal(SignalName.FuelChanged, _currentFuel, MaxFuel);
    }
}
