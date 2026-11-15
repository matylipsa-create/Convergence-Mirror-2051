using System;
using Godot;
using Convergence.Visuals;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class EliteColossus : EnemyController
{
    [Export(PropertyHint.Range, "0.3,20.0,0.1")]
    public float Height { get; set; } = 10.0f;

    [Export]
    public NodePath WeakPointPath { get; set; } = new("CoreWeakPoint");

    [Export]
    public float ShakeOffSeconds { get; set; } = 12.0f;

    [Export(PropertyHint.Range, "0.5,10.0,0.5")]
    public float ClimbChargeFuseSeconds { get; set; } = 2.5f;

    [Export(PropertyHint.Range, "0.1,10.0,0.1")]
    public float EnemyPushRadius { get; set; } = 2.8f;

    [Export(PropertyHint.Range, "0.1,20.0,0.1")]
    public float EnemyPushImpulse { get; set; } = 3.0f;

    [Export(PropertyHint.Range, "0.05,2.0,0.05")]
    public float EnemyPushInterval { get; set; } = 0.25f;

    private PlayerController? _mountedPilot;
    private float _shakeOffTimer;
    private float _chargeTimer;
    private float _chargeDamage;
    private float _enemyPushTimer;
    private bool _chargeArmed;

    public Node3D? WeakPoint { get; private set; }
    public bool IsPilotMounted => _mountedPilot is not null;

    protected override void OnDestroyed()
    {
        base.OnDestroyed();
        GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem")?.Emit(
            GlobalPosition + Vector3.Up * Height * 0.5f,
            Vector3.Up,
            200,
            new Color(0.95f, 0.63f, 0.18f),
            prioritize: true);
    }

    public override void _Ready()
    {
        base._Ready();
        if (!float.IsFinite(Height) || Height is < 0.3f or > 20.0f ||
            !float.IsFinite(ShakeOffSeconds) || ShakeOffSeconds <= 0.0f ||
            !float.IsFinite(ClimbChargeFuseSeconds) || ClimbChargeFuseSeconds <= 0.0f ||
            !float.IsFinite(EnemyPushRadius) || EnemyPushRadius <= 0.0f ||
            !float.IsFinite(EnemyPushImpulse) || EnemyPushImpulse < 0.0f ||
            !float.IsFinite(EnemyPushInterval) || EnemyPushInterval <= 0.0f)
        {
            throw new InvalidOperationException("Elite Colossus physical settings are invalid.");
        }

        Scale = Vector3.One * (Height / 10.0f);
        WeakPoint = GetNodeOrNull<Node3D>(WeakPointPath)
            ?? throw new InvalidOperationException(
                $"Elite Colossus weak point path '{WeakPointPath}' is invalid.");
    }

    public override void _Process(double delta)
    {
        if (_mountedPilot is null || !GodotObject.IsInstanceValid(_mountedPilot))
            return;

        _shakeOffTimer -= (float)delta;
        if (_shakeOffTimer <= 0.0f)
            _mountedPilot.OnEliteShakenOff(this);
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);
        PushNearbyEnemies((float)delta);
        if (!_chargeArmed)
            return;

        _chargeTimer -= (float)delta;
        if (_chargeTimer > 0.0f)
            return;

        _chargeArmed = false;
        ApplyDamage(_chargeDamage);
        GD.Print("[EliteColossus] Climb charge detonated.");
    }

    private void PushNearbyEnemies(float deltaSeconds)
    {
        _enemyPushTimer = Mathf.Max(0.0f, _enemyPushTimer - deltaSeconds);
        Vector3 movement = Velocity;
        movement.Y = 0.0f;
        if (_enemyPushTimer > 0.0f || movement.LengthSquared() < 0.25f)
            return;

        _enemyPushTimer = EnemyPushInterval;
        Vector3 forward = movement.Normalized();
        float radiusSquared = EnemyPushRadius * EnemyPushRadius;
        foreach (Node node in GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is not EnemyController enemy ||
                enemy == this ||
                !GodotObject.IsInstanceValid(enemy) ||
                enemy.CurrentHealth <= 0.0f)
            {
                continue;
            }

            Vector3 offset = enemy.GlobalPosition - GlobalPosition;
            offset.Y = 0.0f;
            float distanceSquared = offset.LengthSquared();
            if (distanceSquared <= 0.0001f ||
                distanceSquared > radiusSquared ||
                offset.Normalized().Dot(forward) < 0.2f)
            {
                continue;
            }

            enemy.ApplyImpulse(forward * EnemyPushImpulse);
        }
    }

    public void OnPilotMount(Node3D pilot)
    {
        if (pilot is not PlayerController player)
            throw new ArgumentException("Only the player can mount an Elite Colossus.", nameof(pilot));
        if (_mountedPilot is not null && _mountedPilot != player)
            throw new InvalidOperationException("The Elite Colossus already has a mounted pilot.");

        _mountedPilot = player;
        _shakeOffTimer = ShakeOffSeconds;
        GD.Print("[EliteColossus] Pilot mounted; the Colossus is trying to shake them off.");
    }

    public void OnPilotDismount(Node3D pilot)
    {
        if (_mountedPilot == pilot)
            _mountedPilot = null;
    }

    public Vector3 GetMountPosition()
    {
        return GetMountPosition(0.65f);
    }

    public Vector3 GetMountPosition(float climbProgress)
    {
        float progress = Mathf.Clamp(climbProgress, 0.15f, 0.9f);
        float shellOffset = Height * 0.14f + 0.45f;
        return GlobalPosition +
            GlobalBasis.Y * (Height * progress) -
            GlobalBasis.Z * shellOffset;
    }

    public void ApplyMountedCriticalDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount));

        ApplyDamage(amount);
    }

    public bool PlantClimbCharge(float damage)
    {
        if (!float.IsFinite(damage) || damage <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(damage));
        if (!IsPilotMounted || _chargeArmed)
            return false;

        _chargeDamage = damage;
        _chargeTimer = ClimbChargeFuseSeconds;
        _chargeArmed = true;
        GD.Print("[EliteColossus] Climb charge planted; detonation in progress.");
        return true;
    }

    public void ResetColossusState()
    {
        _mountedPilot = null;
        _shakeOffTimer = 0.0f;
        _chargeTimer = 0.0f;
        _chargeDamage = 0.0f;
        _chargeArmed = false;
        if (GetNodeOrNull<EliteColossusWeakPoint>(WeakPointPath) is { } weakPoint)
            weakPoint.ResetForPool();
    }

    public void SetColossusPoolActive(bool active)
    {
        GetNodeOrNull<EliteColossusWeakPoint>(WeakPointPath)?.SetPoolActive(active);
    }
}
