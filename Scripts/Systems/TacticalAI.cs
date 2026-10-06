using Godot;

namespace Sinerys.Systems
{
	public partial class TacticalAI : Node
	{
		private enum BehaviorMode
		{
			None,
			SlicingThePie,
			BoundingOverwatch,
			AsynchronousFlank
		}

		private static readonly int[] SliceAngles = { 15, 30, 45, 60 };

		[Signal]
		public delegate void MovementOrderIssuedEventHandler(Node3D unit, Vector3 destination, int step);

		[Signal]
		public delegate void SuppressionOrderIssuedEventHandler(Node3D unit, Vector3 targetPosition);

		[Signal]
		public delegate void RoleAssignedEventHandler(Node3D unit, string role);

		[Signal]
		public delegate void BehaviorCompletedEventHandler(string behavior);

		public int ActionIntervalTicks { get; set; } = 15;

		private TimeManager? _timeManager;
		private BehaviorMode _mode;
		private ulong _nextActionTick;
		private Node3D? _pointMan;
		private Node3D? _firstUnit;
		private Node3D? _secondUnit;
		private Node3D? _thirdUnit;
		private Vector3 _corner;
		private Vector3 _travelDirection;
		private Vector3 _threatPosition;
		private float _stepDistance;
		private int _sliceIndex;
		private bool _firstUnitAdvances;
		private int _flankIndex;

		public override void _Ready()
		{
			_timeManager = GetNodeOrNull<TimeManager>("/root/TimeManager");
			if (_timeManager is null)
			{
				GD.PushError("TacticalAI requires the TimeManager autoload.");
			}
		}

		public override void _PhysicsProcess(double delta)
		{
			if (_mode == BehaviorMode.None || _timeManager is null)
			{
				return;
			}

			if (_timeManager.GetTick() < _nextActionTick)
			{
				return;
			}

			_nextActionTick = _timeManager.GetTick() + (ulong)Mathf.Max(1, ActionIntervalTicks);
			switch (_mode)
			{
				case BehaviorMode.SlicingThePie:
					IssueNextSliceStep();
					break;
				case BehaviorMode.BoundingOverwatch:
					AdvanceBoundingOverwatch();
					break;
				case BehaviorMode.AsynchronousFlank:
					AdvanceAsynchronousFlank();
					break;
			}
		}

		public void StartSlicingThePie(
			Node3D pointMan,
			Vector3 corner,
			Vector3 approachDirection,
			float stepDistance = 1.0f)
		{
			ValidateUnit(pointMan, nameof(pointMan));
			_pointMan = pointMan;
			_corner = corner;
			_travelDirection = NormalizePlanarDirection(approachDirection, nameof(approachDirection));
			_stepDistance = Mathf.Max(0.1f, stepDistance);
			_sliceIndex = -1;
			_mode = BehaviorMode.SlicingThePie;
			_nextActionTick = GetCurrentTick() + (ulong)Mathf.Max(1, ActionIntervalTicks);
			IssueNextSliceStep();
		}

		public void StartBoundingOverwatch(
			Node3D firstUnit,
			Node3D secondUnit,
			Vector3 advanceDirection,
			Vector3 threatPosition,
			float advanceDistance = 3.0f)
		{
			ValidateUnit(firstUnit, nameof(firstUnit));
			ValidateUnit(secondUnit, nameof(secondUnit));
			if (firstUnit == secondUnit)
			{
				throw new System.ArgumentException("Bounding overwatch requires two distinct units.");
			}

			_firstUnit = firstUnit;
			_secondUnit = secondUnit;
			_travelDirection = NormalizePlanarDirection(advanceDirection, nameof(advanceDirection));
			_threatPosition = threatPosition;
			_stepDistance = Mathf.Max(0.1f, advanceDistance);
			_firstUnitAdvances = false;
			_mode = BehaviorMode.BoundingOverwatch;
			AssignBoundingRoles();
			_nextActionTick = GetCurrentTick() + (ulong)Mathf.Max(1, ActionIntervalTicks);
		}

		public void StartAsynchronousFlank(
			Node3D suppressor,
			Node3D firstFlanker,
			Node3D secondFlanker,
			Vector3 threatPosition,
			Vector3 frontalDirection,
			float flankDistance = 5.0f)
		{
			ValidateUnit(suppressor, nameof(suppressor));
			ValidateUnit(firstFlanker, nameof(firstFlanker));
			ValidateUnit(secondFlanker, nameof(secondFlanker));
			if (suppressor == firstFlanker || suppressor == secondFlanker || firstFlanker == secondFlanker)
			{
				throw new System.ArgumentException("Asynchronous flanking requires three distinct units.");
			}

			_firstUnit = suppressor;
			_secondUnit = firstFlanker;
			_thirdUnit = secondFlanker;
			_threatPosition = threatPosition;
			_travelDirection = NormalizePlanarDirection(frontalDirection, nameof(frontalDirection));
			_stepDistance = Mathf.Max(0.1f, flankDistance);
			_flankIndex = 0;
			_mode = BehaviorMode.AsynchronousFlank;
			EmitSignal(SignalName.RoleAssigned, suppressor, "Suprimir");
			EmitSignal(SignalName.RoleAssigned, firstFlanker, "Flanquear");
			EmitSignal(SignalName.RoleAssigned, secondFlanker, "Flanquear");
			EmitSignal(SignalName.SuppressionOrderIssued, suppressor, threatPosition);
			_nextActionTick = GetCurrentTick() + (ulong)Mathf.Max(1, ActionIntervalTicks);
		}

		public void StopBehavior()
		{
			_mode = BehaviorMode.None;
			_pointMan = null;
			_firstUnit = null;
			_secondUnit = null;
			_thirdUnit = null;
		}

		private void IssueNextSliceStep()
		{
			_sliceIndex++;
			if (_sliceIndex >= SliceAngles.Length)
			{
				CompleteBehavior("SlicingThePie");
				return;
			}

			if (_pointMan is null || !GodotObject.IsInstanceValid(_pointMan))
			{
				StopBehavior();
				return;
			}

			int angle = SliceAngles[_sliceIndex];
			Vector3 direction = _travelDirection.Rotated(Vector3.Up, Mathf.DegToRad(angle));
			Vector3 destination = _corner + direction * _stepDistance;
			IssueMovementOrder(_pointMan, destination, angle);
		}

		private void AdvanceBoundingOverwatch()
		{
			if (_firstUnit is null || _secondUnit is null ||
				!GodotObject.IsInstanceValid(_firstUnit) || !GodotObject.IsInstanceValid(_secondUnit))
			{
				StopBehavior();
				return;
			}

			_firstUnitAdvances = !_firstUnitAdvances;
			AssignBoundingRoles();
		}

		private void AssignBoundingRoles()
		{
			if (_firstUnit is null || _secondUnit is null)
			{
				return;
			}

			Node3D advancingUnit = _firstUnitAdvances ? _firstUnit : _secondUnit;
			Node3D coveringUnit = _firstUnitAdvances ? _secondUnit : _firstUnit;
			EmitSignal(SignalName.RoleAssigned, coveringUnit, "Cubrir");
			EmitSignal(SignalName.RoleAssigned, advancingUnit, "Avanzar");
			EmitSignal(SignalName.SuppressionOrderIssued, coveringUnit, _threatPosition);
			Vector3 destination = advancingUnit.GlobalPosition + _travelDirection * _stepDistance;
			IssueMovementOrder(advancingUnit, destination, _firstUnitAdvances ? 1 : 0);
		}

		private void AdvanceAsynchronousFlank()
		{
			if (_firstUnit is null || _secondUnit is null || _thirdUnit is null ||
				!GodotObject.IsInstanceValid(_firstUnit) ||
				!GodotObject.IsInstanceValid(_secondUnit) ||
				!GodotObject.IsInstanceValid(_thirdUnit))
			{
				StopBehavior();
				return;
			}

			EmitSignal(SignalName.SuppressionOrderIssued, _firstUnit, _threatPosition);
			Vector3 lateral = Vector3.Up.Cross(_travelDirection).Normalized();
			if (_flankIndex == 0)
			{
				IssueMovementOrder(
					_secondUnit,
					_threatPosition + lateral * _stepDistance - _travelDirection * _stepDistance,
					1);
				_flankIndex++;
				return;
			}

			if (_flankIndex == 1)
			{
				IssueMovementOrder(
					_thirdUnit,
					_threatPosition + lateral * (_stepDistance * 2.0f) - _travelDirection * _stepDistance,
					2);
				_flankIndex++;
				return;
			}

			CompleteBehavior("AsynchronousFlank");
		}

		private void IssueMovementOrder(Node3D unit, Vector3 destination, int step)
		{
			NavigationAgent3D? navigationAgent = unit.GetNodeOrNull<NavigationAgent3D>("NavigationAgent3D");
			if (navigationAgent is not null)
			{
				navigationAgent.TargetPosition = destination;
			}

			EmitSignal(SignalName.MovementOrderIssued, unit, destination, step);
		}

		private void CompleteBehavior(string behavior)
		{
			_mode = BehaviorMode.None;
			EmitSignal(SignalName.BehaviorCompleted, behavior);
		}

		private ulong GetCurrentTick()
		{
			return _timeManager?.GetTick() ?? 0;
		}

		private static void ValidateUnit(Node3D unit, string parameterName)
		{
			if (unit is null || !GodotObject.IsInstanceValid(unit))
			{
				throw new System.ArgumentNullException(parameterName);
			}
		}

		private static Vector3 NormalizePlanarDirection(Vector3 direction, string parameterName)
		{
			direction.Y = 0.0f;
			if (direction.LengthSquared() < 0.000001f)
			{
				throw new System.ArgumentException("Direction must have a non-zero horizontal component.", parameterName);
			}

			return direction.Normalized();
		}
	}
}
