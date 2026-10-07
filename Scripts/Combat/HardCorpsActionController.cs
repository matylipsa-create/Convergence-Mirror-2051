using Godot;

namespace ConquerOfDarkness;

public enum HardCorpsActionState
{
	Idle,
	Running,
	Jumping,
	Dodging,
	Locked
}

[GlobalClass]
public partial class HardCorpsActionController : Node
{
	[Signal]
	public delegate void StateChangedEventHandler(int previous, int current);

	[Signal]
	public delegate void AimDirectionChangedEventHandler(Vector2 direction);

	[Export]
	public StringName MoveLeftAction { get; set; } = "move_left";

	[Export]
	public StringName MoveRightAction { get; set; } = "move_right";

	[Export]
	public StringName MoveForwardAction { get; set; } = "move_forward";

	[Export]
	public StringName MoveBackAction { get; set; } = "move_back";

	[Export]
	public StringName AimLeftAction { get; set; } = "aim_left";

	[Export]
	public StringName AimRightAction { get; set; } = "aim_right";

	[Export]
	public StringName AimUpAction { get; set; } = "aim_up";

	[Export]
	public StringName AimDownAction { get; set; } = "aim_down";

	[Export]
	public StringName JumpAction { get; set; } = "jump";

	[Export]
	public StringName DodgeAction { get; set; } = "dodge";

	[Export]
	public StringName LockAimAction { get; set; } = "lock_aim";

	public HardCorpsActionState State { get; private set; } = HardCorpsActionState.Idle;
	public Vector2 AimDirection { get; private set; } = Vector2.Up;

	public override void _Process(double delta)
	{
		Vector2 movement = Input.GetVector(
			MoveLeftAction, MoveRightAction, MoveForwardAction, MoveBackAction);
		Vector2 aim = Input.GetVector(
			AimLeftAction, AimRightAction, AimUpAction, AimDownAction);
		UpdateActionState(
			movement,
			Input.IsActionPressed(JumpAction),
			Input.IsActionJustPressed(DodgeAction),
			Input.IsActionPressed(LockAimAction));
		if (aim != Vector2.Zero)
		{
			SetAimDirection(aim, movement != Vector2.Zero);
		}
	}

	public void UpdateActionState(
		Vector2 movement,
		bool jumping,
		bool dodgePressed,
		bool aimLocked)
	{
		HardCorpsActionState next = aimLocked
			? HardCorpsActionState.Locked
			: dodgePressed
				? HardCorpsActionState.Dodging
				: jumping
					? HardCorpsActionState.Jumping
					: movement.LengthSquared() > 0.0001f
						? HardCorpsActionState.Running
						: HardCorpsActionState.Idle;

		if (next == State)
		{
			return;
		}

		HardCorpsActionState previous = State;
		State = next;
		EmitSignal(SignalName.StateChanged, (int)previous, (int)next);
	}

	public void SetAimDirection(Vector2 input, bool isMoving)
	{
		if (input.LengthSquared() <= 0.0001f)
		{
			return;
		}

		int directionCount = isMoving ? 4 : 8;
		float step = Mathf.Tau / directionCount;
		float angle = Mathf.Atan2(input.Y, input.X);
		float snappedAngle = Mathf.Round(angle / step) * step;
		Vector2 next = new(Mathf.Cos(snappedAngle), Mathf.Sin(snappedAngle));
		if (AimDirection.IsEqualApprox(next))
		{
			return;
		}

		AimDirection = next;
		EmitSignal(SignalName.AimDirectionChanged, AimDirection);
	}
}