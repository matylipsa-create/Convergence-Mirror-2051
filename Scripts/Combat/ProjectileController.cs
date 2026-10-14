using Godot;
using System;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class ProjectileController : Node3D
{
    [Export(PropertyHint.Range, "1.0,5000.0,1.0,or_greater")]
    public float Speed { get; set; } = 90.0f;

    [Export(PropertyHint.Range, "0.1,5000.0,0.1,or_greater")]
    public float Damage { get; set; } = 60.0f;

    [Export(PropertyHint.Range, "0.1,120.0,0.1")]
    public float Lifetime { get; set; } = 5.0f;

    [Export]
    public string DamageType { get; set; } = CombatDamageTypes.Physical;

    [Export(PropertyHint.Layers3DPhysics)]
    public uint CollisionMask { get; set; } = uint.MaxValue;

    private Vector3 _direction = Vector3.Forward;
    private Vector3 _previousPosition;
    private float _lifeTimer;
    private Rid _ownerRid;
    private Node3D? _ownerNode;

    internal Action<ProjectileController>? PoolReturnHandler { get; set; }

    public override void _Ready()
    {
        CombatMitigationEngine.ValidateDamageType(DamageType);
        _previousPosition = GlobalPosition;
        _lifeTimer = Mathf.Max(0.1f, Lifetime);
    }

    public void Launch(Vector3 direction)
    {
        if (direction.LengthSquared() <= 0.000001f)
        {
            throw new System.ArgumentException("Projectile direction cannot be zero.", nameof(direction));
        }

        _direction = direction.Normalized();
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

        _direction = BreachAnomalyEffects.Instance?.CurveProjectileDirection(
            GlobalPosition,
            _direction,
            (float)delta) ?? _direction;
        Vector3 nextPosition = GlobalPosition + _direction * Speed * (float)delta;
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
                    player.ApplyDamageFrom(Damage, source, DamageType);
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
}
