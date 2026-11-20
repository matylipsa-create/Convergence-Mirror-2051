using Godot;

namespace Sinerys.Systems
{
	public partial class InputManager : Node
	{
		[Signal] public delegate void TacticalCommandIssuedEventHandler(string command);

		private const float GestureMinDistance = 50f;
		private Vector2 _touchStart;
		private bool _touchActive;

		public override void _Input(InputEvent @event)
		{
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

			if (@event is InputEventKey { Echo: true })
				return;

			if (@event.IsActionPressed("attack"))
				EmitSignal(SignalName.TacticalCommandIssued, "Atacar");
			else if (@event.IsActionPressed("parry"))
				EmitSignal(SignalName.TacticalCommandIssued, "Defensa");
			else if (@event.IsActionPressed("medkit"))
				EmitSignal(SignalName.TacticalCommandIssued, "Curar");
			else if (@event.IsActionPressed("interact"))
				EmitSignal(SignalName.TacticalCommandIssued, "Items");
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
