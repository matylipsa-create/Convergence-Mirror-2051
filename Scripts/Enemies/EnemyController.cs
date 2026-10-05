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

    [Export]
    public StringName PlayerGroup { get; set; } = "Player";

    [Export(PropertyHint.Range, "1.0,1000.0,1.0")]
    public float MaxHealth { get; set; } = 80.0f;

    private Node3D? _player;
    private float _gravity;
    private float _health;
    private float _attackTimer;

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
        AttackRange = Mathf.Max(0.0f, AttackRange);
        AttackDamage = Mathf.Max(0.0f, AttackDamage);
        AttackCooldown = Mathf.Max(0.05f, AttackCooldown);
        _player = FindPlayer();

        if (_player is null)
        {
            GD.PushError(
                $"{nameof(EnemyController)} could not find a Node3D in group '{PlayerGroup}'.");
        }
    }

    public void ApplyImpulse(Vector3 impulse)
    {
        Velocity += impulse;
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
            QueueFree();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (P2PNetworkManager.Instance is { IsNetworkActive: true, IsHost: false })
        {
            return;
        }

        float deltaSeconds = (float)delta;
        float timeScale = TemporalScaleState.GetEffectiveTimeScale(GlobalPosition);
        _attackTimer = Mathf.Max(0.0f, _attackTimer - (float)delta);
        Vector3 velocity = Velocity;

        if (!IsOnFloor())
        {
            velocity.Y -= _gravity * deltaSeconds * timeScale;
        }

        if (_player is null || !GodotObject.IsInstanceValid(_player))
        {
            _player = FindPlayer();
        }

        if (_player is not null)
        {
            Vector3 offset = _player.GlobalPosition - GlobalPosition;
            offset.Y = 0.0f;
            float distanceSquared = offset.LengthSquared();
            float stoppingDistance = Mathf.Max(StoppingDistance, 0.0f);

            if (distanceSquared > stoppingDistance * stoppingDistance &&
                distanceSquared > RotationEpsilonSquared)
            {
                Vector3 direction = offset / Mathf.Sqrt(distanceSquared);
                velocity.X = direction.X * MoveSpeed;
                velocity.Z = direction.Z * MoveSpeed;

                float targetAngle = Mathf.Atan2(-direction.X, -direction.Z);
                float rotationWeight = 1.0f - Mathf.Exp(
                    -Mathf.Max(RotationSpeed, 0.0f) * timeScale * deltaSeconds);
                Rotation = new Vector3(
                    Rotation.X,
                    Mathf.LerpAngle(Rotation.Y, targetAngle, rotationWeight),
                    Rotation.Z);
            }
            else
            {
                Decelerate(ref velocity, deltaSeconds * timeScale);
            }
        }
        else
        {
            Decelerate(ref velocity, deltaSeconds * timeScale);
        }

        Velocity = velocity * timeScale;
        MoveAndSlide();
        Velocity /= timeScale;

        if (_attackTimer <= 0.0f)
        {
            foreach (Node node in GetTree().GetNodesInGroup("Player"))
            {
                if (node is Node3D target &&
                    target.GlobalPosition.DistanceSquaredTo(GlobalPosition) <= AttackRange * AttackRange)
                {
                    _attackTimer = AttackCooldown;
                    EmitSignal(SignalName.AttackRequested, target);
                    break;
                }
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

    private void Decelerate(ref Vector3 velocity, float deltaSeconds)
    {
        float decelerationStep = Mathf.Max(Deceleration, 0.0f) * deltaSeconds;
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

            receiver.ApplyDamage(AttackDamage);
            damagedTargets.Add(target);
        }

        EmitSignal(SignalName.AttackResolved, damagedTargets);
    }
}
