using Godot;
using System;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class ProjectileController : Node3D
{
    private const string GravitySetting = "physics/3d/default_gravity";
    private const string GravityDirectionSetting = "physics/3d/default_gravity_vector";

    [Export(PropertyHint.Range, "1.0,5000.0,1.0,or_greater")]
    public float Speed { get; set; } = 90.0f;

    [Export(PropertyHint.Range, "0.1,5000.0,0.1,or_greater")]
    public float Damage { get; set; } = 60.0f;

    [Export(PropertyHint.Range, "0.1,120.0,0.1")]
    public float Lifetime { get; set; } = 5.0f;

    [Export(PropertyHint.Layers3DPhysics)]
    public uint CollisionMask { get; set; } = uint.MaxValue;

    [Export(PropertyHint.Range, "0.0,5.0,0.05")]
    public float GravityScale { get; private set; } = 1.0f;

    [Export(PropertyHint.Range, "0.0,100.0,0.1")]
    public float ImpactImpulse { get; private set; } = 4.0f;

    private Vector3 _direction = Vector3.Forward;
    private Vector3 _velocity;
    private Vector3 _gravity;
    private Vector3 _previousPosition;
    private float _lifeTimer;
    private Rid _ownerRid;
    private Node3D? _ownerNode;

    internal Action<ProjectileController>? PoolReturnHandler { get; set; }

    public override void _Ready()
    {
        if (!float.IsFinite(GravityScale) || GravityScale < 0.0f ||
            !float.IsFinite(ImpactImpulse) || ImpactImpulse < 0.0f)
        {
            throw new InvalidOperationException("Projectile gravity or impact impulse is invalid.");
        }

        float gravityMagnitude = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        Vector3 gravityDirection = ProjectSettings
            .GetSetting(GravityDirectionSetting, Vector3.Down)
            .AsVector3();
        if (!float.IsFinite(gravityMagnitude) || gravityMagnitude < 0.0f ||
            !IsFinite(gravityDirection) || gravityDirection.LengthSquared() <= 0.000001f)
        {
            throw new InvalidOperationException("Project gravity settings are invalid for projectiles.");
        }

        _gravity = gravityDirection.Normalized() * gravityMagnitude;
        _previousPosition = GlobalPosition;
        _lifeTimer = Mathf.Max(0.1f, Lifetime);
    }

    public void Launch(Vector3 direction)
    {
        if (direction.LengthSquared() <= 0.000001f)
        {
            throw new System.ArgumentException("Projectile direction cannot be zero.", nameof(direction));
        }
        if (!float.IsFinite(Speed) || Speed <= 0.0f)
            throw new System.InvalidOperationException("Projectile speed must be finite and positive.");

        _direction = direction.Normalized();
        _velocity = _direction * Speed;
        _previousPosition = GlobalPosition;
    }

    public void SetOwnerRid(Rid ownerRid)
    {
        _ownerRid = ownerRid;
    }

    public void SetOwnerNode(Node3D ownerNode)
    {
        ArgumentNullException.ThrowIfNull(ownerNode);
        _ownerNode = ownerNode;
    }

    internal void ResetForPool()
    {
        _direction = Vector3.Forward;
        _velocity = Vector3.Zero;
        _previousPosition = GlobalPosition;
        _lifeTimer = Mathf.Max(0.1f, Lifetime);
        _ownerRid = default;
        _ownerNode = null;
    }

    internal void SetPoolActive(bool active)
    {
        Visible = active;
        ProcessMode = active ? Node.ProcessModeEnum.Inherit : Node.ProcessModeEnum.Disabled;
    }

    public override void _PhysicsProcess(double delta)
    {
        _lifeTimer -= (float)delta;
        if (_lifeTimer <= 0.0f)
        {
            ReturnToPoolOrFree();
            return;
        }

        Vector3 curvedDirection = BreachAnomalyEffects.Instance?.CurveProjectileDirection(
            GlobalPosition,
            _velocity.Normalized(),
            (float)delta) ?? _velocity.Normalized();
        if (curvedDirection.LengthSquared() > 0.000001f)
            _direction = curvedDirection.Normalized();

        _velocity = _direction * _velocity.Length() + _gravity * GravityScale * (float)delta;
        Vector3 nextPosition = GlobalPosition + _velocity * (float)delta;
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
            _previousPosition, nextPosition, CollisionMask);
        if (_ownerRid.IsValid)
        {
            query.Exclude = new Godot.Collections.Array<Rid> { _ownerRid };
        }

        query.CollideWithAreas = true;
        if (GetWorld3D().DirectSpaceState.IntersectRay(query).TryGetValue(
                "collider", out Variant colliderVariant) &&
            colliderVariant.AsGodotObject() is Node collider)
        {
            DamageTarget(collider);
            ReturnToPoolOrFree();
            return;
        }

        GlobalPosition = nextPosition;
        _previousPosition = nextPosition;
    }

    private void DamageTarget(Node collider)
    {
        if (ImpactImpulse > 0.0f && _velocity.LengthSquared() > 0.000001f)
        {
            Node? ancestor = collider;
            while (ancestor is not null)
            {
                if (ancestor is EnemyController enemy)
                {
                    enemy.ApplyImpulse(_velocity.Normalized() * ImpactImpulse);
                    break;
                }

                ancestor = ancestor.GetParent();
            }
        }

        Node? current = collider;
        while (current is not null)
        {
            if (current is IDamageReceiver receiver)
            {
                if (receiver is PlayerController player)
                {
                    Node3D? source = _ownerNode is { } owner && GodotObject.IsInstanceValid(owner)
                        ? owner
                        : null;
                    player.ApplyDamageFrom(Damage, source);
                }
                else
                {
                    receiver.ApplyDamage(Damage);
                }
                return;
            }

            current = current.GetParent();
        }
    }

    private void ReturnToPoolOrFree()
    {
        if (PoolReturnHandler is { } returnToPool)
            returnToPool(this);
        else
            QueueFree();
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
