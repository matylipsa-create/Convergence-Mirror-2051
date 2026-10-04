using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class PlayerController : CharacterBody3D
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

    [Export(PropertyHint.Range, "0.0001,0.02,0.0001")]
    public float MouseSensitivity { get; set; } = 0.0025f;

    [Export(PropertyHint.Range, "30.0,89.0,1.0")]
    public float MaximumLookAngle { get; set; } = 85.0f;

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

    private float _gravity;
    private SynerisAnchor? _synerisAnchor;
    private Camera3D? _camera;
    private Node3D? _cameraPivot;
    private WeaponController? _weapon;
    private Vector2 _previousInput;
    private static readonly StringName InputTag = new("player.movement");

    public override void _Ready()
    {
        _gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        _synerisAnchor = GetTree().GetFirstNodeInGroup("SynerisAnchor") as SynerisAnchor;
        _camera = GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
        _cameraPivot = GetNodeOrNull<Node3D>("CameraPivot");
        _weapon = _camera?.GetNodeOrNull<WeaponController>("WeaponController");
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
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

        if (!IsOnFloor())
        {
            velocity.Y -= _gravity * deltaSeconds;
        }
        else if (Input.IsActionJustPressed(JumpAction))
        {
            velocity.Y = JumpVelocity;
        }

        Vector2 input = Input.GetVector(
            MoveLeftAction,
            MoveRightAction,
            MoveForwardAction,
            MoveBackAction);

        if (Input.IsActionJustPressed("fire") && _camera is not null && _weapon is not null)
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
    }
}
