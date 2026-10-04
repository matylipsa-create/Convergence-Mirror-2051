using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class MobileEntityController : CharacterBody3D, IDamageReceiver
{
    private const string GravitySetting = "physics/3d/default_gravity";

    [Signal]
    public delegate void HealthChangedEventHandler(float current, float maximum);

    [Signal]
    public delegate void DestroyedEventHandler();

    [Signal]
    public delegate void AttackRequestedEventHandler(Node3D target);

    [Signal]
    public delegate void AttackResolvedEventHandler(Godot.Collections.Array<Node3D> targets);

    [Export]
    public MobileUnitProfile? Profile { get; set; }

    [Export]
    public StringName TargetGroup { get; set; } = "Player";

    protected Node3D? Target { get; private set; }
    protected float TargetDistanceSquared { get; set; }

    private float _maxHealth = 100.0f;
    private float _health = 100.0f;
    private float _moveSpeed = 5.0f;
    private float _acceleration = 8.0f;
    private float _stoppingDistance = 2.0f;
    private float _separationDistance = 1.5f;
    private float _attackRange = 3.0f;
    private float _attackDamage = 10.0f;
    private float _attackCooldown = 1.0f;
    private float _perceptionInterval = 0.2f;
    private float _perceptionTimer;
    private float _attackTimer;
    private float _gravity;

    public float Health => _health;
    public float MaxHealth => _maxHealth;
    public float TimeScale => TemporalScaleState.GetEffectiveTimeScale(GlobalPosition);
    protected float MoveSpeed => _moveSpeed;
    protected float StoppingDistance => _stoppingDistance;
    protected float SeparationDistance => _separationDistance;
    protected float AttackRange => _attackRange;
    protected float AttackDamage => _attackDamage;
    protected virtual bool UsesAutomaticAttack => true;

    public override void _Ready()
    {
        AttackRequested += OnAttackRequested;
        _gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        ApplyProfile();
        AddToGroup("SynerisMobileUnits");
        AddToGroup($"SynerisKind:{Profile?.Kind.ToString() ?? "Unspecified"}");
        RefreshTarget();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (P2PNetworkManager.Instance is { IsNetworkActive: true, IsHost: false })
        {
            return;
        }

        float dt = (float)delta;
        float timeScale = TemporalScaleState.GetEffectiveTimeScale(GlobalPosition);
        _perceptionTimer -= dt;
        _attackTimer = Mathf.Max(0.0f, _attackTimer - dt);

        if (_perceptionTimer <= 0.0f || Target is null || !GodotObject.IsInstanceValid(Target))
        {
            RefreshTarget();
            _perceptionTimer = _perceptionInterval;
        }

        Vector3 velocity = Velocity;
        if (Profile?.UsesGroundGravity != false && !IsOnFloor())
        {
            velocity.Y -= _gravity * dt * timeScale;
        }

        Vector3 desiredDirection = GetDesiredDirection();
        Vector3 desiredVelocity = desiredDirection * _moveSpeed;
        float accelerationStep = _acceleration * dt * timeScale;
        velocity.X = Mathf.MoveToward(velocity.X, desiredVelocity.X, accelerationStep);
        if (Profile?.UsesGroundGravity == false)
        {
            velocity.Y = Mathf.MoveToward(velocity.Y, desiredVelocity.Y, accelerationStep);
        }

        velocity.Z = Mathf.MoveToward(velocity.Z, desiredVelocity.Z, accelerationStep);
        Velocity = velocity * timeScale;
        MoveAndSlide();
        Velocity /= timeScale;

        if (UsesAutomaticAttack &&
            Target is not null &&
            TargetDistanceSquared <= _attackRange * _attackRange &&
            _attackTimer <= 0.0f)
        {
            _attackTimer = _attackCooldown;
            EmitSignal(SignalName.AttackRequested, Target);
        }
    }

    public void Configure(MobileUnitProfile profile)
    {
        Profile = profile ?? throw new System.ArgumentNullException(nameof(profile));
        ApplyProfile();
    }

    public virtual void ApplyDamage(float amount)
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
        EmitSignal(SignalName.HealthChanged, _health, _maxHealth);
        if (_health <= 0.0f)
        {
            EmitSignal(SignalName.Destroyed);
            QueueFree();
        }
    }

    public void ApplyImpulse(Vector3 impulse)
    {
        Velocity += impulse;
    }

    protected virtual Vector3 GetDesiredDirection()
    {
        if (Target is null)
        {
            return Vector3.Zero;
        }

        Vector3 offset = Target.GlobalPosition - GlobalPosition;
        if (Profile?.UsesGroundGravity != false)
        {
            offset.Y = 0.0f;
        }

        TargetDistanceSquared = offset.LengthSquared();

        float stoppingDistance = Mathf.Max(_stoppingDistance, _separationDistance);
        if (TargetDistanceSquared <= stoppingDistance * stoppingDistance ||
            TargetDistanceSquared <= 0.000001f)
        {
            return Vector3.Zero;
        }

        return offset / Mathf.Sqrt(TargetDistanceSquared);
    }

    protected virtual void OnAttackRequested(Node3D requestedTarget)
    {
        Godot.Collections.Array<Node3D> damagedTargets = new();
        foreach (Node node in GetTree().GetNodesInGroup("Player"))
        {
            if (node is not Node3D target ||
                target.GlobalPosition.DistanceSquaredTo(GlobalPosition) > _attackRange * _attackRange ||
                target is not IDamageReceiver receiver)
            {
                continue;
            }

            receiver.ApplyDamage(_attackDamage);
            damagedTargets.Add(target);
        }

        EmitSignal(SignalName.AttackResolved, damagedTargets);
    }

    protected void RequestAttack()
    {
        if (Target is null || _attackTimer > 0.0f ||
            TargetDistanceSquared > _attackRange * _attackRange)
        {
            return;
        }

        _attackTimer = _attackCooldown;
        EmitSignal(SignalName.AttackRequested, Target);
    }

    private void ApplyProfile()
    {
        if (Profile is null)
        {
            return;
        }

        _maxHealth = Mathf.Max(1.0f, Profile.MaxHealth);
        _health = _maxHealth;
        _moveSpeed = Mathf.Max(0.0f, Profile.MoveSpeed);
        _acceleration = Mathf.Max(0.0f, Profile.Acceleration);
        _stoppingDistance = Mathf.Max(0.0f, Profile.StoppingDistance);
        _separationDistance = Mathf.Max(0.0f, Profile.SeparationDistance);
        _attackRange = Mathf.Max(0.0f, Profile.AttackRange);
        _attackDamage = Mathf.Max(0.0f, Profile.AttackDamage);
        _attackCooldown = Mathf.Max(0.05f, Profile.AttackCooldown);
        _perceptionInterval = Mathf.Max(0.05f, Profile.PerceptionInterval);
    }

    private void RefreshTarget()
    {
        Node? candidate = GetTree().GetFirstNodeInGroup(TargetGroup);
        Target = candidate is Node3D node3D ? node3D : null;
        if (Target is null)
        {
            TargetDistanceSquared = float.PositiveInfinity;
        }
    }
}
