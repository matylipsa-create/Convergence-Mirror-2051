using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class EnemyController : CharacterBody3D, IDamageReceiver
{
	private const string GravitySetting = "physics/3d/default_gravity";
	private const float RotationEpsilonSquared = 0.000001f;

	[Export(PropertyHint.Range, "0.1,30.0,0.1,or_greater")]
	public float MoveSpeed { get; set; } = 3.5f;

	[Export(PropertyHint.Range, "0.0,10.0,0.05,or_greater")]
	public float StoppingDistance { get; set; } = 1.0f;

	[Export(PropertyHint.Range, "0.1,30.0,0.1,or_greater")]
	public float RotationSpeed { get; set; } = 10.0f;

	[Export(PropertyHint.Range, "0.1,50.0,0.1,or_greater")]
	public float Deceleration { get; set; } = 12.0f;

	[Export(PropertyHint.Range, "0.1,100.0,0.1")]
	public float AttackRange { get; set; } = 3.0f;

	[Export(PropertyHint.Range, "0.0,10000.0,0.1")]
	public float AttackDamage { get; set; } = 10.0f;

	[Export(PropertyHint.Range, "0.05,60.0,0.05")]
	public float AttackCooldown { get; set; } = 1.0f;

	[Export(PropertyHint.Range, "0.02,1.0,0.02")]
	public float AttackSearchInterval { get; set; } = 0.1f;

	[Export(PropertyHint.Range, "1,8,1")]
	public int SimulationTickInterval { get; set; } = 1;

	[Export(PropertyHint.Range, "0.0,2.0,0.05")]
	public float BaseAggression { get; set; } = 1.0f;

	[Export]
	public StringName PlayerGroup { get; set; } = "Player";

	[Export(PropertyHint.Range, "1.0,1000.0,1.0")]
	public float MaxHealth { get; set; } = 80.0f;

	private Node3D? _player;
	private PredatorBehaviorController? _predatorBehavior;
	private float _gravity;
	private float _health;
	private float _attackTimer;
	private float _attackSearchTimer;
	private Node.ProcessModeEnum _poolProcessMode;
	private uint _poolCollisionLayer;
	private uint _poolCollisionMask;
	private bool _poolWasInEnemiesGroup;
	private ulong _nextSimulationFrame;
	private double _accumulatedSimulationDelta;
	private bool _simulationFrameInitialized;
	private EnemyData? _enemyData;

	internal Action<EnemyController>? PoolReturnHandler { get; set; }

	[Signal]
	public delegate void HealthChangedEventHandler(float current, float maximum);

	[Signal]
	public delegate void DestroyedEventHandler();

	[Signal]
	public delegate void AttackRequestedEventHandler(Node3D target);

	[Signal]
	public delegate void AttackResolvedEventHandler(Godot.Collections.Array<Node3D> targets);

	public override void _Ready()
	{
		AttackRequested += OnAttackRequested;
		_gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
		_health = Mathf.Max(1.0f, MaxHealth);
		_poolProcessMode = ProcessMode;
		_poolCollisionLayer = CollisionLayer;
		_poolCollisionMask = CollisionMask;
		_poolWasInEnemiesGroup = IsInGroup("Enemies");
		_predatorBehavior = GetNodeOrNull<PredatorBehaviorController>("PredatorBehaviorController");
		_predatorBehavior?.InitializeBehaviorForTier();
		if (_predatorBehavior is not null)
		{
			MoveSpeed = _predatorBehavior.BaseMovementSpeed;
			BaseAggression = _predatorBehavior.Aggression;
		}
		AttackRange = Mathf.Max(0.0f, AttackRange);
		AttackDamage = Mathf.Max(0.0f, AttackDamage);
		AttackCooldown = Mathf.Max(0.05f, AttackCooldown);
		AttackSearchInterval = Mathf.Max(0.02f, AttackSearchInterval);
		SimulationTickInterval = Mathf.Clamp(SimulationTickInterval, 1, 8);
		_player = FindPlayer();

		if (_player is null)
		{
			GD.PushError(
				$"{nameof(EnemyController)} could not find a Node3D in group '{PlayerGroup}'.");
		}
	}

	public override void _ExitTree()
	{
		AttackRequested -= OnAttackRequested;
	}

	public void ApplyImpulse(Vector3 impulse)
	{
		Velocity += impulse;
	}

	public string GetEnemyId() => _enemyData?.Id ?? "default";
	public EnemyData? ProfileData => _enemyData;

	public void Configure(EnemyData data)
	{
		ArgumentNullException.ThrowIfNull(data);
		if (IsInsideTree())
			throw new InvalidOperationException("Enemy profiles must be applied before the enemy enters the scene tree.");
		if (string.IsNullOrWhiteSpace(data.Id) ||
			data.Health <= 0 ||
			data.Damage < 0 ||
			!float.IsFinite(data.Speed) ||
			data.Speed <= 0.0f)
		{
			throw new ArgumentException("Enemy profile contains invalid identity or combat stats.", nameof(data));
		}

		_enemyData = data;
		MaxHealth = data.Health;
		_health = MaxHealth;
		AttackDamage = data.Damage;
		MoveSpeed = data.Speed;
	}

	public float CalculateAggression()
	{
		float visibility = WeatherSystem.Instance?.CurrentVisibility ?? 1.0f;
		float darkness = 1.0f - Mathf.Clamp(visibility, 0.0f, 1.0f);
		return Mathf.Clamp(BaseAggression * (1.0f + darkness), 0.0f, 2.0f);
	}

	public void ApplyDamage(float amount)
	{
		if (amount < 0.0f)
		{
			throw new System.ArgumentOutOfRangeException(nameof(amount), "Damage cannot be negative.");
		}

		if (_health <= 0.0f || amount == 0.0f)
		{
			return;
		}

		_health = Mathf.Max(0.0f, _health - amount);
		EmitSignal(SignalName.HealthChanged, _health, MaxHealth);
		if (_health <= 0.0f)
		{
			EmitSignal(SignalName.Destroyed);
			if (PoolReturnHandler is { } returnToPool)
				returnToPool(this);
			else
				QueueFree();
		}
	}

	internal void ResetForPool()
	{
		_health = Mathf.Max(1.0f, MaxHealth);
		Velocity = Vector3.Zero;
		_attackTimer = 0.0f;
		_attackSearchTimer = 0.0f;
		_accumulatedSimulationDelta = 0.0;
		_simulationFrameInitialized = false;
		_player = FindPlayer();
	}

	internal void SetSimulationTickInterval(int interval)
	{
		SimulationTickInterval = Mathf.Clamp(interval, 1, 8);
		_simulationFrameInitialized = false;
		_accumulatedSimulationDelta = 0.0;
	}

	internal void SetPoolActive(bool active)
	{
		Visible = active;
		ProcessMode = active ? _poolProcessMode : Node.ProcessModeEnum.Disabled;
		SetDeferred("collision_layer", active ? _poolCollisionLayer : 0u);
		SetDeferred("collision_mask", active ? _poolCollisionMask : 0u);

		if (active && _poolWasInEnemiesGroup)
			AddToGroup("Enemies");
		else
			RemoveFromGroup("Enemies");
	}

	public override void _PhysicsProcess(double delta)
	{
		if (P2PNetworkManager.Instance is { IsNetworkActive: true, IsHost: false })
		{
			return;
		}

		if (_player is null || !GodotObject.IsInstanceValid(_player))
			_player = FindPlayer();

		double simulationDelta = delta;
		if (SimulationTickInterval > 1)
		{
			ulong physicsFrame = Engine.GetPhysicsFrames();
			if (!_simulationFrameInitialized)
			{
				ulong phase = GetInstanceId() % (ulong)SimulationTickInterval;
				_nextSimulationFrame = physicsFrame + phase;
				_simulationFrameInitialized = true;
			}

			if (physicsFrame < _nextSimulationFrame)
			{
				_accumulatedSimulationDelta += delta;
				return;
			}

			simulationDelta += _accumulatedSimulationDelta;
			_accumulatedSimulationDelta = 0.0;
			_nextSimulationFrame = physicsFrame + (ulong)SimulationTickInterval;
		}
		else if (_accumulatedSimulationDelta > 0.0)
		{
			simulationDelta += _accumulatedSimulationDelta;
			_accumulatedSimulationDelta = 0.0;
		}

		float deltaSeconds = (float)simulationDelta;
		float timeScale = TemporalScaleState.GetEffectiveTimeScale(GlobalPosition);
		_attackTimer = Mathf.Max(0.0f, _attackTimer - deltaSeconds);
		_attackSearchTimer = Mathf.Max(0.0f, _attackSearchTimer - deltaSeconds);
		Vector3 velocity = Velocity;

		if (!IsOnFloor())
		{
			velocity.Y -= _gravity * deltaSeconds;
		}

		if (_player is not null)
		{
			float aggression = CalculateAggression();
			float movementMultiplier = aggression > 1.5f
				? 1.25f
				: aggression < 0.8f
					? 0.65f
					: 1.0f;
			bool cautious = aggression < 0.8f;
			Vector3 offset = _player.GlobalPosition - GlobalPosition;
			offset.Y = 0.0f;
			float distanceSquared = offset.LengthSquared();
			float stoppingDistance = Mathf.Max(StoppingDistance, 0.0f);

			if (!cautious && distanceSquared > stoppingDistance * stoppingDistance &&
				distanceSquared > RotationEpsilonSquared)
			{
				Vector3 direction = offset / Mathf.Sqrt(distanceSquared);
				velocity.X = direction.X * MoveSpeed * movementMultiplier;
				velocity.Z = direction.Z * MoveSpeed * movementMultiplier;

				float targetAngle = Mathf.Atan2(-direction.X, -direction.Z);
				float scaledRotationSpeed = Mathf.Max(RotationSpeed, 0.0f) * timeScale;
				float rotationWeight = 1.0f - Mathf.Exp(-scaledRotationSpeed * deltaSeconds);
				Rotation = new Vector3(
					Rotation.X,
					Mathf.LerpAngle(Rotation.Y, targetAngle, rotationWeight),
					Rotation.Z);
			}
			else
			{
				Decelerate(ref velocity, deltaSeconds, timeScale);
			}
		}
		else
		{
			Decelerate(ref velocity, deltaSeconds, timeScale);
		}

		Velocity = velocity * timeScale;
		MoveAndSlide();
		Velocity /= timeScale;

		if (_attackTimer <= 0.0f && _attackSearchTimer <= 0.0f)
		{
			_attackSearchTimer = AttackSearchInterval;
			if (_player is not null &&
				_player.GlobalPosition.DistanceSquaredTo(GlobalPosition) <= AttackRange * AttackRange)
			{
				_attackTimer = _predatorBehavior?.GetAttackIntervalSeconds() ?? AttackCooldown;
				EmitSignal(SignalName.AttackRequested, _player);
			}
		}
	}

	private Node3D? FindPlayer()
	{
		Node? groupedPlayer = GetTree().GetFirstNodeInGroup(PlayerGroup);
		if (groupedPlayer is Node3D player)
		{
			return player;
		}

		return GetTree().CurrentScene?.GetNodeOrNull<Node3D>("Player");
	}

	private void Decelerate(ref Vector3 velocity, float deltaSeconds, float timeScale)
	{
		float scaledDeceleration = Mathf.Max(Deceleration, 0.0f) * timeScale;
		float decelerationStep = scaledDeceleration * deltaSeconds;
		velocity.X = Mathf.MoveToward(velocity.X, 0.0f, decelerationStep);
		velocity.Z = Mathf.MoveToward(velocity.Z, 0.0f, decelerationStep);
	}

	private void OnAttackRequested(Node3D requestedTarget)
	{
		Godot.Collections.Array<Node3D> damagedTargets = new();
		foreach (Node node in GetTree().GetNodesInGroup("Player"))
		{
			if (node is not Node3D target ||
				target.GlobalPosition.DistanceSquaredTo(GlobalPosition) > AttackRange * AttackRange ||
				target is not IDamageReceiver receiver)
			{
				continue;
			}

			float aggression = CalculateAggression();
			float damageMultiplier = aggression > 1.5f
				? 1.25f
				: aggression < 0.8f
					? 0.75f
					: 1.0f;
			receiver.ApplyDamage(AttackDamage * damageMultiplier);
			damagedTargets.Add(target);
		}

		EmitSignal(SignalName.AttackResolved, damagedTargets);
	}
}
