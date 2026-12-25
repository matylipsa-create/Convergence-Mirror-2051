using System;
using System.Collections.Generic;
using Convergence.Binders;
using Convergence.Audio;
using Convergence.Combat;
using Convergence.Visuals;
using Godot;
using Sinerys.Vision.Core;

namespace ConquerOfDarkness;

public enum EnemyCombatPosture : byte
{
	Upright,
	Quadruped
}

[GlobalClass]
public partial class EnemyController : CharacterBody3D, IDamageReceiver
{
	private const string GravitySetting = "physics/3d/default_gravity";
	private const string DeathDebrisScenePath = "res://Scenes/Combat/DebrisPiece.tscn";
	private const int MaximumDeathDebrisInWorld = 64;
	private const float RotationEpsilonSquared = 0.000001f;
	private const float FocusCounterDamageMultiplier = 1.15f;
	private const float BeastMovementMultiplier = 1.15f;
	private const float BeastVisualScaleX = 1.15f;
	private const float BeastVisualScaleY = 0.78f;
	private const float BeastVisualScaleZ = 1.15f;
	private const float BeastVisualPitchRadians = -0.18f;
	private const float QuadrupedBodyHeightRatio = 0.72f;
	private const float MultiplayerAoeRangeMultiplier = 1.5f;
	private const float PatternFeintDelaySeconds = 0.35f;
	public const float AttackTelegraphDurationSeconds = 0.4f;
	private const float SteeringResponsiveness = 10.0f;
	private const float PlayerLookupInterval = 0.5f;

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

	[Export(PropertyHint.Range, "0.1,10000.0,0.1,or_greater")]
	public float KnockbackMass { get; set; } = 1.0f;

	[Export(PropertyHint.Range, "0,8,1")]
	public int DeathDebrisCount { get; set; } = 2;

	public bool MovementCircle { get; set; }
	public int Stability { get; set; } = 10;
	public bool MovementGlitch { get; set; }
	public bool ShockwaveStep { get; set; }
	public bool GroupBiasHigh { get; set; }
	public float PauseDuration { get; set; }

	private Node3D? _player;
	private float _playerLookupTimer;
	private PredatorBehaviorController? _predatorBehavior;
	private MovementComponent? _movementComponent;
	private MemoryComponent? _memoryComponent;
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
	private PackedScene? _deathDebrisScene;
	private AudioVariantPlayer3D? _attackSfx;
	private Timer? _attackWindupTimer;
	private CollisionShape3D? _bodyCollisionShape;
	private Shape3D? _baseBodyShape;
	private CapsuleShape3D? _quadrupedBodyShape;
	private Vector3 _baseBodyShapePosition;
	private Node3D? _visualRoot;
	private Vector3 _baseVisualScale = Vector3.One;
	private Vector3 _baseVisualPosition;
	private Vector3 _baseVisualRotation;
	private float _baseMoveSpeed;
	private float _baseAttackRange;
	private float _baseAttackDamage;
	private bool _baseMovementCircle;
	private bool _baseGroupBiasHigh;
	private CombatPatternBranch _combatPatternBranch;
	private bool _patternFeintPending;
	private bool _attackWindupPending;
	private bool _multiPlayerAoeRequired;
	private readonly SteeringNeighbor[] _steeringNeighbors =
		new SteeringNeighbor[DeterministicSteering.MaximumNeighborCount];
	private int _steeringNeighborCount;
	private int _steeringStableId;
	private Vector3 _smoothedSteeringDirection;
	private bool _hasSmoothedSteeringDirection;

	internal Action<EnemyController>? PoolReturnHandler { get; set; }

	[Signal]
	public delegate void HealthChangedEventHandler(float current, float maximum);

	[Signal]
	public delegate void DestroyedEventHandler();

	[Signal]
	public delegate void AttackRequestedEventHandler(Node3D target);

	[Signal]
	public delegate void AttackResolvedEventHandler(Godot.Collections.Array<Node3D> targets);

	[Signal]
	public delegate void ShockwaveStepTriggeredEventHandler(Vector3 position);

	[Signal]
	public delegate void AttackFeintedEventHandler(Node3D target);

	public CombatPatternBranch CurrentCombatPattern => _combatPatternBranch;
	public EnemyStudyDecision StudyDecision => _memoryComponent?.StudyDecision ?? default;
	public string StudiedRoute => _memoryComponent?.StudiedRoute ?? string.Empty;
	public string LocalizedStudyBehavior => _memoryComponent?.LocalizedStudyBehavior ?? string.Empty;
	public string LocalizedStudySignal => _memoryComponent?.LocalizedStudySignal ?? string.Empty;
	public string LocalizedPath => _memoryComponent?.LocalizedPath ?? string.Empty;
	public EnemyCombatPosture CombatPosture { get; private set; }
	public bool IsMultiPlayerAoeRequired => _multiPlayerAoeRequired;
	public bool IsAttackFeintPending => _patternFeintPending;

	public static EnemyCombatPosture ResolveCombatPosture(CombatPatternBranch branch) =>
		branch == CombatPatternBranch.D
			? EnemyCombatPosture.Quadruped
			: EnemyCombatPosture.Upright;

	public override void _Ready()
	{
		AttackRequested += OnAttackRequested;
		Destroyed += OnDestroyed;
		_gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
		_health = Mathf.Max(1.0f, MaxHealth);
		if (!float.IsFinite(KnockbackMass) || KnockbackMass <= 0.0f ||
			DeathDebrisCount is < 0 or > 8)
		{
			throw new InvalidOperationException("Enemy knockback mass or death debris count is invalid.");
		}

		_deathDebrisScene = GD.Load<PackedScene>(DeathDebrisScenePath)
			?? throw new InvalidOperationException(
				$"Enemy death debris scene could not be loaded: '{DeathDebrisScenePath}'.");
		_memoryComponent = GetNodeOrNull<MemoryComponent>("MemoryComponent");
		_memoryComponent?.Bind(this);
		_poolProcessMode = ProcessMode;
		_poolCollisionLayer = CollisionLayer;
		_poolCollisionMask = CollisionMask;
		_poolWasInEnemiesGroup = IsInGroup("Enemies");
		_predatorBehavior = GetNodeOrNull<PredatorBehaviorController>("PredatorBehaviorController");
		_attackSfx = GetNodeOrNull<AudioVariantPlayer3D>("AttackSfx");
		_attackWindupTimer = new Timer
		{
			Name = "AttackWindupTimer",
			OneShot = true,
			WaitTime = AttackTelegraphDurationSeconds
		};
		_attackWindupTimer.Timeout += ResolveTelegraphedAttack;
		AddChild(_attackWindupTimer);
		_movementComponent = GetNodeOrNull<MovementComponent>("MovementComponent");
		_predatorBehavior?.InitializeBehaviorForTier();
		if (_predatorBehavior is not null)
		{
			MoveSpeed = _predatorBehavior.BaseMovementSpeed;
			BaseAggression = _predatorBehavior.Aggression;
		}
		_movementComponent?.ApplyToEnemy();
		AttackRange = Mathf.Max(0.0f, AttackRange);
		AttackDamage = Mathf.Max(0.0f, AttackDamage);
		AttackCooldown = Mathf.Max(0.05f, AttackCooldown);
		AttackSearchInterval = Mathf.Max(0.02f, AttackSearchInterval);
		SimulationTickInterval = Mathf.Clamp(SimulationTickInterval, 1, 8);
		_baseMoveSpeed = MoveSpeed;
		_baseAttackRange = AttackRange;
		_baseAttackDamage = AttackDamage;
		_baseMovementCircle = MovementCircle;
		_baseGroupBiasHigh = GroupBiasHigh;
		_bodyCollisionShape = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
		if (_bodyCollisionShape is not null)
		{
			_baseBodyShape = _bodyCollisionShape.Shape;
			_baseBodyShapePosition = _bodyCollisionShape.Position;
			if (_baseBodyShape is CapsuleShape3D capsuleShape)
			{
				_quadrupedBodyShape = CreateQuadrupedBodyShape(capsuleShape);
			}
		}
		_visualRoot = GetNodeOrNull<Node3D>("EnemyVisual");
		if (_visualRoot is not null)
		{
			_baseVisualScale = _visualRoot.Scale;
			_baseVisualPosition = _visualRoot.Position;
			_baseVisualRotation = _visualRoot.Rotation;
		}
		_player = FindPlayer();

		if (_player is null)
		{
			GD.PushError(
				$"{nameof(EnemyController)} could not find a Node3D in group '{PlayerGroup}'.");
		}
	}

	public override void _EnterTree()
	{
		if (_quadrupedBodyShape is null &&
			_baseBodyShape is CapsuleShape3D capsuleShape)
		{
			_quadrupedBodyShape = CreateQuadrupedBodyShape(capsuleShape);
			if (_combatPatternBranch == CombatPatternBranch.D &&
				_bodyCollisionShape is not null &&
				GodotObject.IsInstanceValid(_bodyCollisionShape))
			{
				_bodyCollisionShape.Shape = _quadrupedBodyShape;
				_bodyCollisionShape.Position = new Vector3(
					_baseBodyShapePosition.X,
					_baseBodyShapePosition.Y * QuadrupedBodyHeightRatio,
					_baseBodyShapePosition.Z);
			}
		}
	}

	public override void _ExitTree()
	{
		AttackRequested -= OnAttackRequested;
		Destroyed -= OnDestroyed;
		PoolReturnHandler = null;
		if (_attackWindupTimer is not null &&
			GodotObject.IsInstanceValid(_attackWindupTimer))
		{
			_attackWindupTimer.Timeout -= ResolveTelegraphedAttack;
			_attackWindupTimer.Stop();
		}

		if (_bodyCollisionShape is not null &&
			GodotObject.IsInstanceValid(_bodyCollisionShape) &&
			_baseBodyShape is not null)
		{
			_bodyCollisionShape.Shape = _baseBodyShape;
			_bodyCollisionShape.Position = _baseBodyShapePosition;
		}
		_quadrupedBodyShape = null;
	}

	private static CapsuleShape3D CreateQuadrupedBodyShape(CapsuleShape3D capsuleShape)
	{
		CapsuleShape3D quadrupedBodyShape = capsuleShape.Duplicate() as CapsuleShape3D
			?? throw new InvalidOperationException(
				"Could not duplicate the enemy collision capsule for quadruped posture.");
		quadrupedBodyShape.Height = Mathf.Max(
			quadrupedBodyShape.Radius * 2.0f,
			capsuleShape.Height * QuadrupedBodyHeightRatio);
		return quadrupedBodyShape;
	}

	protected virtual void OnDestroyed()
	{
		SpawnDeathDebris();
		GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem")?.Emit(
			GlobalPosition + Vector3.Up * 0.85f,
			Vector3.Up,
			28);
	}

	public void ApplyImpulse(Vector3 impulse)
	{
		if (!float.IsFinite(impulse.X) ||
			!float.IsFinite(impulse.Y) ||
			!float.IsFinite(impulse.Z))
		{
			throw new ArgumentOutOfRangeException(nameof(impulse), "Impulse must be finite.");
		}

		Velocity += impulse / KnockbackMass;
	}

	private void SpawnDeathDebris()
	{
		Node? parent = GetParent();
		if (DeathDebrisCount == 0 || parent is null || _deathDebrisScene is null)
			return;

		int activeDebrisCount = GetTree().GetNodesInGroup("PhysicsDebris").Count;
		int spawnCount = Math.Min(DeathDebrisCount, MaximumDeathDebrisInWorld - activeDebrisCount);
		if (spawnCount <= 0)
			return;

		var random = new RandomNumberGenerator
		{
			Seed = GetInstanceId() ^ Engine.GetPhysicsFrames()
		};
		for (int i = 0; i < spawnCount; i++)
		{
			DebrisPiece debris = _deathDebrisScene.Instantiate<DebrisPiece>();
			Vector3 direction = new(
				random.RandfRange(-1.0f, 1.0f),
				random.RandfRange(0.35f, 1.0f),
				random.RandfRange(-1.0f, 1.0f));
			direction = direction.Normalized();

			parent.AddChild(debris);
			debris.GlobalPosition = GlobalPosition + Vector3.Up * 0.6f + direction * 0.2f;
			debris.Launch(
				Velocity,
				direction * random.RandfRange(2.0f, 4.0f),
				direction * random.RandfRange(0.5f, 2.0f));
		}
	}

	public string GetEnemyId() => _enemyData?.Id ?? "default";
	public EnemyData? ProfileData => _enemyData;
	public float CurrentHealth => _health;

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
		ApplyTemplateAppearance(data);
	}

	private void ApplyTemplateAppearance(EnemyData data)
	{
		ProceduralEnemyVisualBinder? visual =
			GetNodeOrNull<ProceduralEnemyVisualBinder>("EnemyVisual");
		visual?.Configure(data);

		MeshInstance3D? weakPoint = GetNodeOrNull<MeshInstance3D>("ThreatEye");
		if (weakPoint is null)
			return;

		Color weakPointColor = data.WeakPoint switch
		{
			"Magenta" => new Color(1.0f, 0.13f, 0.65f),
			"Cian" => new Color(0.0f, 1.0f, 1.0f),
			_ => Colors.Red
		};
		var weakPointMaterial = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			AlbedoColor = weakPointColor,
			EmissionEnabled = true,
			Emission = weakPointColor,
			EmissionEnergyMultiplier = 1.8f
		};
		weakPoint.SetSurfaceOverrideMaterial(0, weakPointMaterial);
	}

	public float CalculateAggression()
	{
		float visibility = WeatherSystem.Instance?.CurrentVisibility ?? 1.0f;
		float darkness = 1.0f - Mathf.Clamp(visibility, 0.0f, 1.0f);
		float worldMultiplier = GlobalManager.Instance.GetAggressionForEnemy(GetEnemyId()) / 0.5f;
		return Mathf.Clamp(BaseAggression * (1.0f + darkness) * worldMultiplier, 0.0f, 2.0f);
	}

	public void ApplyDamage(float amount)
	{
		if (!float.IsFinite(amount) || amount < 0.0f)
		{
			throw new System.ArgumentOutOfRangeException(
				nameof(amount), "Damage must be finite and non-negative.");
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
		_attackWindupPending = false;
		_attackWindupTimer?.Stop();
		_accumulatedSimulationDelta = 0.0;
		_simulationFrameInitialized = false;
		_player = FindPlayer();
		_playerLookupTimer = 0.0f;
		_steeringNeighborCount = 0;
		_steeringStableId = 0;
		_hasSmoothedSteeringDirection = false;
		_predatorBehavior?.ResetForPool();
		_movementComponent?.ResetForPool();
		_memoryComponent?.ResetForPool();
	}

	internal void SetSteeringStableId(int stableId)
	{
		if (stableId <= 0)
			throw new ArgumentOutOfRangeException(nameof(stableId));

		_steeringStableId = stableId;
		_hasSmoothedSteeringDirection = false;
		_movementComponent?.SetStableId(stableId);
	}

	internal void SetSteeringNeighbors(IReadOnlyList<EnemyController> enemies)
	{
		ArgumentNullException.ThrowIfNull(enemies);
		_steeringNeighborCount = 0;
		for (int index = 0;
			index < enemies.Count && _steeringNeighborCount < _steeringNeighbors.Length;
			index++)
		{
			EnemyController enemy = enemies[index];
			if (enemy == this || !GodotObject.IsInstanceValid(enemy))
				continue;

			_steeringNeighbors[_steeringNeighborCount++] = new SteeringNeighbor(
				enemy.GlobalPosition,
				enemy._steeringStableId);
		}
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

		if (!active)
		{
			_steeringNeighborCount = 0;
			_hasSmoothedSteeringDirection = false;
		}
	}

	public void ApplyCombatPatternDecision(CombatPatternDecision decision)
	{
		if (_combatPatternBranch != decision.SelectedBranch)
		{
			_patternFeintPending = false;
			_hasSmoothedSteeringDirection = false;
		}
		_combatPatternBranch = decision.SelectedBranch;
		CombatPosture = ResolveCombatPosture(_combatPatternBranch);
		_multiPlayerAoeRequired = decision.IsMultiPlayerAoeRequired;
		MoveSpeed = _baseMoveSpeed;
		AttackRange = _baseAttackRange;
		AttackDamage = _baseAttackDamage;
		MovementCircle = _baseMovementCircle;
		GroupBiasHigh = _baseGroupBiasHigh;

		if (_bodyCollisionShape is not null &&
			GodotObject.IsInstanceValid(_bodyCollisionShape))
		{
			_bodyCollisionShape.Shape = _baseBodyShape;
			_bodyCollisionShape.Position = _baseBodyShapePosition;
		}

		if (_visualRoot is not null && GodotObject.IsInstanceValid(_visualRoot))
		{
			_visualRoot.Scale = _baseVisualScale;
			_visualRoot.Position = _baseVisualPosition;
			_visualRoot.Rotation = _baseVisualRotation;
		}

		if (_combatPatternBranch == CombatPatternBranch.C)
		{
			AttackDamage = _baseAttackDamage * FocusCounterDamageMultiplier;
		}
		else if (_combatPatternBranch == CombatPatternBranch.D)
		{
			MoveSpeed = _baseMoveSpeed * BeastMovementMultiplier;
			MovementCircle = true;
			GroupBiasHigh = true;
			if (_bodyCollisionShape is not null &&
				_quadrupedBodyShape is not null &&
				GodotObject.IsInstanceValid(_bodyCollisionShape))
			{
				_bodyCollisionShape.Shape = _quadrupedBodyShape;
				_bodyCollisionShape.Position = new Vector3(
					_baseBodyShapePosition.X,
					_baseBodyShapePosition.Y * QuadrupedBodyHeightRatio,
					_baseBodyShapePosition.Z);
			}
			if (_visualRoot is not null && GodotObject.IsInstanceValid(_visualRoot))
			{
				_visualRoot.Scale = _baseVisualScale * new Vector3(
					BeastVisualScaleX,
					BeastVisualScaleY,
					BeastVisualScaleZ);
				_visualRoot.Position = _baseVisualPosition + Vector3.Down * 0.1f;
				_visualRoot.Rotation = _baseVisualRotation +
					new Vector3(BeastVisualPitchRadians, 0.0f, 0.0f);
			}
		}

		if (_multiPlayerAoeRequired)
			AttackRange = _baseAttackRange * MultiplayerAoeRangeMultiplier;

		if (IsInsideTree())
		{
			if (_combatPatternBranch == CombatPatternBranch.None)
				RemoveMeta("CombatPatternBranch");
			else
				SetMeta("CombatPatternBranch", _combatPatternBranch.ToString());
			SetMeta("CombatPosture", CombatPosture.ToString());
		}
	}

	internal bool TryStartPatternFeint(Node3D target)
	{
		ArgumentNullException.ThrowIfNull(target);
		if (!GodotObject.IsInstanceValid(target) ||
			_combatPatternBranch != CombatPatternBranch.F ||
			_patternFeintPending)
		{
			return false;
		}

		_patternFeintPending = true;
		_attackTimer = PatternFeintDelaySeconds;
		EmitSignal(SignalName.AttackFeinted, target);
		return true;
	}

	public override void _PhysicsProcess(double delta)
	{
		if (P2PNetworkManager.Instance is { IsNetworkActive: true, IsHost: false })
		{
			return;
		}

		RefreshCachedPlayer(delta);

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
		if (_patternFeintPending &&
			(_combatPatternBranch != CombatPatternBranch.F ||
			 _player is null ||
			 _player.GlobalPosition.DistanceSquaredTo(GlobalPosition) > AttackRange * AttackRange))
		{
			_patternFeintPending = false;
		}

		float timeScale = TemporalScaleState.GetEffectiveTimeScale(GlobalPosition);
		bool wasOnFloor = IsOnFloor();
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
			Vector3 targetPosition = GetCommandedMovementTarget(_player.GlobalPosition);
			Vector3 offset = targetPosition - GlobalPosition;
			offset.Y = 0.0f;
			float distanceSquared = offset.LengthSquared();
			float stoppingDistance = _patternFeintPending
				? 0.0f
				: Mathf.Max(StoppingDistance, 0.0f);

			bool paused = _movementComponent?.ShouldPause(deltaSeconds) == true;
			if (!paused && !cautious && distanceSquared > stoppingDistance * stoppingDistance &&
				distanceSquared > RotationEpsilonSquared)
			{
				SteeringMode steeringMode = ResolveSteeringMode(
					_combatPatternBranch,
					_patternFeintPending,
					MovementCircle,
					_memoryComponent?.StudyDecision is { } studyDecision
						? (studyDecision.HasStudyObservation && studyDecision.IsBiasThresholdMet
							? studyDecision.SelectedBranch
							: EnemyStudyBranch.None)
						: EnemyStudyBranch.None);
				Vector3 direction = DeterministicSteering.CalculateDesiredDirection(
					GlobalPosition,
					targetPosition,
					_steeringNeighbors.AsSpan(0, _steeringNeighborCount),
					_steeringStableId,
					steeringMode,
					(_steeringStableId & 1) == 0 ? -1.0f : 1.0f,
					GroupBiasHigh);
				if (direction == Vector3.Zero)
					direction = DeterministicSteering.NormalizePlanar(offset, Vector3.Zero);
				if (_hasSmoothedSteeringDirection)
				{
					direction = DeterministicSteering.SmoothDirection(
						_smoothedSteeringDirection,
						direction,
						SteeringResponsiveness,
						deltaSeconds);
				}
				_smoothedSteeringDirection = direction;
				_hasSmoothedSteeringDirection = direction != Vector3.Zero;

				float glitch = _movementComponent?.GetMovementGlitch(deltaSeconds) ?? 0.0f;
				if (glitch != 0.0f)
					direction = direction.Rotated(Vector3.Up, glitch);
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
				_hasSmoothedSteeringDirection = false;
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
		if (ShockwaveStep && !wasOnFloor && IsOnFloor())
			EmitSignal(SignalName.ShockwaveStepTriggered, GlobalPosition);

		if (_attackTimer <= 0.0f && _attackSearchTimer <= 0.0f)
		{
			_attackSearchTimer = AttackSearchInterval;
			if (_player is not null &&
				_player.GlobalPosition.DistanceSquaredTo(GlobalPosition) <= AttackRange * AttackRange)
			{
				if (_combatPatternBranch == CombatPatternBranch.F &&
					TryStartPatternFeint(_player))
				{
					return;
				}

				_patternFeintPending = false;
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

	private void RefreshCachedPlayer(double delta)
	{
		if (_player is not null && GodotObject.IsInstanceValid(_player))
			return;

		_player = null;
		_playerLookupTimer -= (float)delta;
		if (_playerLookupTimer > 0.0f)
			return;

		_playerLookupTimer = PlayerLookupInterval;
		_player = FindPlayer();
	}

	internal static SteeringMode ResolveSteeringMode(
		CombatPatternBranch branch,
		bool feintPending,
		bool movementCircle)
		=> ResolveSteeringMode(branch, feintPending, movementCircle, EnemyStudyBranch.None);

	// StudiedRoute consumption (deterministic, zero per-frame cost): once the
	// MemoryComponent bias reaches >=60% over >=RequiredObservations samples,
	// the studied branch's route steers the enemy — C: direct approach,
	// D: flank, F: evasive feint (same shape as the combat-pattern branch).
	// Unqualified study (None) falls back to the pattern/movement resolution.
	internal static SteeringMode ResolveSteeringMode(
		CombatPatternBranch branch,
		bool feintPending,
		bool movementCircle,
		EnemyStudyBranch studiedBranch)
	{
		if (feintPending)
			return SteeringMode.Evasive;
		if (studiedBranch is EnemyStudyBranch.D or EnemyStudyBranch.F)
			return studiedBranch == EnemyStudyBranch.D
				? SteeringMode.Flank
				: SteeringMode.Evasive;
		if (branch == CombatPatternBranch.D)
			return SteeringMode.Flank;
		if (studiedBranch == EnemyStudyBranch.C)
			return SteeringMode.Approach;
		return movementCircle ? SteeringMode.Strafe : SteeringMode.Approach;
	}

	private Vector3 GetCommandedMovementTarget(Vector3 fallback)
	{
		if (HasMeta("SquadMoveTarget") &&
			GetMeta("SquadMoveTarget").VariantType == Variant.Type.Vector3)
		{
			return GetMeta("SquadMoveTarget").AsVector3();
		}

		if (HasMeta("GambitMoveTarget") &&
			GetMeta("GambitMoveTarget").VariantType == Variant.Type.Vector3)
		{
			return GetMeta("GambitMoveTarget").AsVector3();
		}

		return fallback;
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
		if (_attackWindupPending)
			return;

		_attackWindupPending = true;
		(_attackWindupTimer
			?? throw new InvalidOperationException("Enemy attack windup timer is not initialized."))
			.Start(AttackTelegraphDurationSeconds);
		if (requestedTarget is PlayerController player &&
			player.GlobalPosition.DistanceSquaredTo(GlobalPosition) <= AttackRange * AttackRange)
		{
			player.NotifyIncomingAttack();
		}
	}

	private void ResolveTelegraphedAttack()
	{
		_attackWindupPending = false;
		Godot.Collections.Array<Node3D> damagedTargets = new();
		foreach (Node node in GetTree().GetNodesInGroup("Player"))
		{
			if (node is not Node3D target ||
				target.GlobalPosition.DistanceSquaredTo(GlobalPosition) > AttackRange * AttackRange ||
				target is not IDamageReceiver receiver)
			{
				continue;
			}

			if (target is PlayerController parryingPlayer &&
				parryingPlayer.TryParryIncomingAttack(this))
				continue;

			float aggression = CalculateAggression();
			float damageMultiplier = aggression > 1.5f
				? 1.25f
				: aggression < 0.8f
					? 0.75f
					: 1.0f;
			float damage = AttackDamage * damageMultiplier;
			if (target is PlayerController player && GetMeta(
					"SonicDistortionActive", false).AsBool())
			{
				player.ApplySonicSanityDrain(damage);
			}
			else
			{
				receiver.ApplyDamage(damage);
			}
			if (target is PlayerController operatorPlayer)
			{
				Vector3 hordePush = operatorPlayer.GlobalPosition - GlobalPosition;
				hordePush.Y = 0.0f;
				if (hordePush.LengthSquared() > 0.000001f)
					operatorPlayer.ApplyHordeKnockback(hordePush.Normalized() * 2.0f + Vector3.Up);
			}
			damagedTargets.Add(target);
		}

		if (damagedTargets.Count > 0)
			_attackSfx?.PlayRandom();
		EmitSignal(SignalName.AttackResolved, damagedTargets);
	}

	internal void PlayImpactSfx() => _attackSfx?.PlayRandom();
}
