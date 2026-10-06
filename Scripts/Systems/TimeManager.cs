using Godot;

namespace Sinerys.Systems
{
	public partial class TimeManager : Node
	{
		public ulong TickIndex { get; private set; }
		public float GameTime { get; private set; }
		public float Delta { get; private set; }

		public ulong GetTick() => TickIndex;

		public float GetGameTime() => GameTime;

		public float GetDelta() => Delta;

		public override void _PhysicsProcess(double delta)
		{
			Delta = (float)delta;
			GameTime += Delta;
			TickIndex++;
		}
	}
}
