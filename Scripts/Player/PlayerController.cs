using Godot;
using Sinerys.Visuals;
using Sinerys.Vision.Systems;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class PlayerController : CharacterBody3D, IDamageReceiver, IGambitActionExecutor
{
    private const string GravitySetting = "physics/3d/default_gravity";

    [Export(PropertyHint.Range, "0.1,30.0,0.1,or_greater")]
    public float MoveSpeed { get; set; } = 5.0f;

    [Export(PropertyHint.Range, "0.1,30.0,0.1,or_greater")]
    public float GroundAcceleration { get; set; } = 24.0f;

    [Export(PropertyHint.Range, "0.1,50.0,0.1,or_greater")]
    public float GroundDeceleration { get; set; } = 30.0f;

    [Export(PropertyHint.Range, "0.1,20.0,0.1,or_greater")]
    public float JumpVelocity { get; set; } = 4.5f;

    [Export(PropertyHint.Range, "0.0,0.5,0.01")]
    public float CoyoteTimeSeconds { get; set; } = 0.1f;

    [Export(PropertyHint.Range, "0.0001,0.02,0.0001")]
    public float MouseSensitivity { get; set; } = 0.0025f;

    [Export(PropertyHint.Range, "30.0,89.0,1.0")]
    public float MaximumLookAngle { get; set; } = 85.0f;

    [Export(PropertyHint.Range, "1.0,10000.0,1.0")]
    public float MaxHealth { get; set; } = 100.0f;

    [Export]
    public StringName MoveLeftAction { get; set; } = "move_left";

    [Export]
    public StringName MoveRightAction { get; set; } = "move_right";

    [Export]
    public StringName MoveForwardAction { get; set; } = "move_forward";

    [Export]
    public StringName MoveBackAction { get; set; } = "move_back";

    [Export]
    public StringName JumpAction { get; set; } = "jump";

    [Export]
    public NodePath TacticalCameraPath { get; set; } = new("TacticalCamera3D");

    private float _gravity;
    private SynerisAnchor? _synerisAnchor;
    private Camera3D? _camera;
    private DynamicCamera3D? _dynamicCamera;
    private TacticalCamera? _tacticalCamera;
    private Node3D? _cameraPivot;
    private WeaponController? _weapon;
    private InputBuffer? _inputBuffer;
    private Vector2 _previousInput;
    private float _health = 100.0f;
    private float _coyoteTimeRemaining;
    private bool _isDead;
    private bool _isThirdPersonCameraActive;
    private static readonly StringName InputTag = new("player.movement");

    [Signal]
    public delegate void DamageTakenEventHandler(float amount, float health);

    [Signal]
    public delegate void DiedEventHandler();

    public float Health => _health;
    public bool IsDead => _isDead;

    public override void _Ready()
    {
        _health = Mathf.Max(1.0f, MaxHealth);
        AddToGroup("Player");
        _gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        _synerisAnchor = GetTree().GetFirstNodeInGroup("SynerisAnchor") as SynerisAnchor;
        _camera = GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
        _dynamicCamera = GetNodeOrNull<DynamicCamera3D>("DynamicCamera3D");
        _tacticalCamera = GetNodeOrNull<TacticalCamera>(TacticalCameraPath);
        _cameraPivot = GetNodeOrNull<Node3D>("CameraPivot");
        _weapon = _camera?.GetNodeOrNull<WeaponController>("WeaponController");
        _inputBuffer = new InputBuffer();
        AddChild(_inputBuffer);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public void ApplyDamage(float amount)
    {
        if (amount <= 0.0f || _isDead)
        {
            return;
        }

        _health = Mathf.Max(0.0f, _health - amount);
        EmitSignal(SignalName.DamageTaken, amount, _health);
        if (_health <= 0.0f)
        {
            _isDead = true;
            EmitSignal(SignalName.Died);
        }
    }

    public bool TryExecuteGambitAction(GambitAction action)
    {
        if (!CanExecuteGambitAction(action) || _isDead || _camera is null || _weapon is null)
        {
            return false;
        }

        Node3D? target = FindNearestEnemy();
        if (target is null)
            return false;

        Vector3 direction = target.GlobalPosition - _camera.GlobalPosition;
        if (direction.LengthSquared() <= 0.0001f)
            return false;

        _weapon.Fire(direction.Normalized());
        return true;
    }

    public bool CanExecuteGambitAction(GambitAction action) =>
        action is GambitAction.AttackNearbyEnemy or GambitAction.AttackSingleEnemy;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(JumpAction))
            _inputBuffer?.RegisterPress(JumpAction.ToString());
        if (@event.IsActionPressed("fire"))
            _inputBuffer?.RegisterPress("fire");

        if (@event is InputEventKey tacticalToggle &&
            tacticalToggle.Pressed &&
            !tacticalToggle.Echo &&
            tacticalToggle.Keycode == Key.C)
        {
            if (_tacticalCamera is not null)
            {
                if (_tacticalCamera.Current)
                {
                    _camera?.MakeCurrent();
                }
                else
                {
                    _tacticalCamera.MakeCurrent();
                }
            }

            return;
        }

        if (@event is InputEventKey cameraToggle &&
            cameraToggle.Pressed &&
            !cameraToggle.Echo &&
            cameraToggle.Keycode == Key.V)
        {
            _isThirdPersonCameraActive = !_isThirdPersonCameraActive;
            if (_isThirdPersonCameraActive)
            {
                _dynamicCamera?.Activate();
            }
            else
            {
                _camera?.MakeCurrent();
            }

            return;
        }

        if (@event is InputEventKey keyEvent &&
            keyEvent.Pressed &&
            keyEvent.Keycode == Key.Escape)
        {
            Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                ? Input.MouseModeEnum.Visible
                : Input.MouseModeEnum.Captured;
            return;
        }

        if (@event is not InputEventMouseMotion mouseMotion ||
            Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            return;
        }

        RotateY(-mouseMotion.Relative.X * MouseSensitivity);
        if (_cameraPivot is not null)
        {
            Vector3 pivotRotation = _cameraPivot.Rotation;
            float maxPitch = Mathf.DegToRad(MaximumLookAngle);
            pivotRotation.X = Mathf.Clamp(
                pivotRotation.X - mouseMotion.Relative.Y * MouseSensitivity,
                -maxPitch,
                maxPitch);
            _cameraPivot.Rotation = pivotRotation;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float deltaSeconds = (float)delta;
        Vector3 velocity = Velocity;
        bool onFloor = IsOnFloor();

        if (onFloor)
        {
            _coyoteTimeRemaining = Mathf.Max(0.0f, CoyoteTimeSeconds);
        }
        else
        {
            velocity.Y -= _gravity * deltaSeconds;
            _coyoteTimeRemaining = Mathf.Max(0.0f, _coyoteTimeRemaining - deltaSeconds);
        }

        if (_inputBuffer?.WasPressedRecently(JumpAction.ToString()) == true &&
            (onFloor || _coyoteTimeRemaining > 0.0f))
        {
            velocity.Y = JumpVelocity;
            _coyoteTimeRemaining = 0.0f;
            _inputBuffer.Consume(JumpAction.ToString());
        }

        Vector2 input = Input.GetVector(
            MoveLeftAction,
            MoveRightAction,
            MoveForwardAction,
            MoveBackAction);

        if (_camera is not null &&
            _weapon is not null &&
            _inputBuffer?.ConsumeIfPressedRecently("fire") == true)
        {
            _weapon.Fire(-_camera.GlobalBasis.Z);
        }

        if (input != _previousInput)
        {
            _previousInput = input;
            _synerisAnchor?.PublishInput(InputTag, input.Length(), new Vector3(input.X, 0.0f, input.Y));
        }

        Vector3 localDirection = new(input.X, 0.0f, input.Y);
        Vector3 direction = (GlobalBasis * localDirection).Normalized();
        float acceleration = input == Vector2.Zero ? GroundDeceleration : GroundAcceleration;

        velocity.X = Mathf.MoveToward(
            velocity.X, direction.X * MoveSpeed, acceleration * deltaSeconds);
        velocity.Z = Mathf.MoveToward(
            velocity.Z, direction.Z * MoveSpeed, acceleration * deltaSeconds);

        Velocity = velocity;
        MoveAndSlide();
        if (IsOnFloor())
            _coyoteTimeRemaining = Mathf.Max(0.0f, CoyoteTimeSeconds);
    }

    private Node3D? FindNearestEnemy()
    {
        Node3D? nearest = null;
        float nearestDistanceSquared = float.PositiveInfinity;
        foreach (Node node in GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is not Node3D candidate ||
                !GodotObject.IsInstanceValid(candidate))
            {
                continue;
            }

            float distanceSquared = GlobalPosition.DistanceSquaredTo(candidate.GlobalPosition);
            if (distanceSquared >= nearestDistanceSquared)
                continue;

            nearest = candidate;
            nearestDistanceSquared = distanceSquared;
        }

        return nearest;
    }
}
