using Godot;

namespace Sinerys.Systems
{
	public partial class InputManager : Node
	{
		[Signal] public delegate void TacticalCommandIssuedEventHandler(string command);
		[Signal] public delegate void AegisUnleashedRequestedEventHandler();

		private const float GestureMinDistance = 50f;
		private Vector2 _touchStart;
		private bool _touchActive;

		public override void _Input(InputEvent @event)
		{
			if (@event.IsActionPressed("aegis_unleashed"))
				EmitSignal(SignalName.AegisUnleashedRequested);

			if (@event is InputEventScreenTouch touch)
			{
				if (touch.Pressed)
				{
					_touchStart = touch.Position;
					_touchActive = true;
				}
				else if (_touchActive)
				{
					_touchActive = false;
					CheckRadial(touch.Position);
				}
			}

			if (@event is InputEventKey key && key.Pressed && !key.Echo)
			{
				if (key.Keycode == Key.Q) EmitSignal(SignalName.TacticalCommandIssued, "Atacar");
				if (key.Keycode == Key.E) EmitSignal(SignalName.TacticalCommandIssued, "Defensa");
				if (key.Keycode == Key.R) EmitSignal(SignalName.TacticalCommandIssued, "Curar");
				if (key.Keycode == Key.F) EmitSignal(SignalName.TacticalCommandIssued, "Items");
			}
		}

		private void CheckRadial(Vector2 end)
		{
			Vector2 delta = end - _touchStart;
			if (delta.Length() < GestureMinDistance) return;

			float angle = Mathf.RadToDeg(Mathf.Atan2(delta.Y, delta.X));
			string cmd;
			if (angle >= -45 && angle < 45) cmd = "Atacar";
			else if (angle >= 45 && angle < 135) cmd = "Items";
			else if (angle >= -135 && angle < -45) cmd = "Curar";
			else cmd = "Defensa";
			EmitSignal(SignalName.TacticalCommandIssued, cmd);
		}
	}
}
