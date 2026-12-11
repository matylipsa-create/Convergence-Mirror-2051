using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class DynamicCamera3D : Node3D
{
    [Export]
    public NodePath PlayerPath { get; set; } = new("..");

    [Export(PropertyHint.Range, "0.1,30.0,0.1")]
    public float FollowSpeed { get; set; } = 12.0f;

    [Export]
    public Vector3 CameraOffset { get; set; } = new(0.0f, 2.5f, 4.0f);

    public float LookPitch { get; set; }

    private Node3D? _player;
    private SpringArm3D? _springArm;

    public Camera3D? Camera { get; private set; }

    public override void _Ready()
    {
        _player = GetNodeOrNull<Node3D>(PlayerPath);
        _springArm = GetNodeOrNull<SpringArm3D>("SpringArm3D");
        Camera = _springArm?.GetNodeOrNull<Camera3D>("Camera3D");

        if (_player is null)
        {
            GD.PushError($"{nameof(DynamicCamera3D)} could not find its player at '{PlayerPath}'.");
            SetProcess(false);
            return;
        }

        if (_springArm is null || Camera is null)
        {
            GD.PushError($"{nameof(DynamicCamera3D)} requires SpringArm3D/Camera3D children.");
            SetProcess(false);
            return;
        }

        TopLevel = true;
        _springArm.Position = new Vector3(CameraOffset.X, 0.0f, 0.0f);
        _springArm.SpringLength = Mathf.Abs(CameraOffset.Z);
        Camera.Rotation = new Vector3(0.0f, Mathf.Pi, 0.0f);
        GlobalPosition = GetTargetPosition();
        UpdateCameraRotation();
    }

    public override void _Process(double delta)
    {
        // Managed flag first: IsInstanceValid(_player) on a freed native
        // instance throws ObjectDisposedException (Godot 4.7 C#). When the
        // parent player exits the tree this camera's cached reference goes
        // stale, so drop it instead of probing disposed native state.
        if (_player is null ||
            (_player is PlayerController pc && pc.IsTeardownStarted) ||
            !GodotObject.IsInstanceValid(_player))
        {
            _player = null;
            return;
        }

        float followWeight = 1.0f - Mathf.Exp(-Mathf.Max(0.0f, FollowSpeed) * (float)delta);
        GlobalPosition = GlobalPosition.Lerp(GetTargetPosition(), followWeight);
        UpdateCameraRotation();
    }

    public void Activate()
    {
        Camera?.MakeCurrent();
    }

    private Vector3 GetTargetPosition()
    {
        return _player!.GlobalPosition + Vector3.Up * CameraOffset.Y;
    }

    private void UpdateCameraRotation()
    {
        if (_player is null)
        {
            return;
        }

        GlobalRotation = new Vector3(
            LookPitch,
            _player.GlobalRotation.Y + Mathf.Pi,
            0.0f);
    }
}
