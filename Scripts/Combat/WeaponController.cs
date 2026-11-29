using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public abstract partial class WeaponController : Node3D
{
    [Export(PropertyHint.Range, "0.1,5000.0,0.1,or_greater")]
    public float Damage { get; set; } = 25.0f;

    [Export(PropertyHint.Range, "1.0,1000.0,1.0,or_greater")]
    public float Range { get; set; } = 100.0f;

    [Export(PropertyHint.Range, "0.0,100.0,0.1")]
    public float ImpactImpulse { get; set; } = 1.5f;

    [Export]
    public NodePath MuzzlePath { get; set; } = new(".");

    [Signal]
    public delegate void FiredEventHandler(Vector3 origin, Vector3 direction);

    protected Node3D? Muzzle { get; private set; }

    public override void _Ready()
    {
        if (!float.IsFinite(ImpactImpulse) || ImpactImpulse < 0.0f)
            throw new System.InvalidOperationException("Weapon impact impulse must be finite and non-negative.");

        Muzzle = GetNodeOrNull<Node3D>(MuzzlePath);
        if (Muzzle is null)
        {
            throw new System.InvalidOperationException($"Weapon muzzle path '{MuzzlePath}' is invalid.");
        }
    }

    public void Fire(Vector3 direction)
    {
        if (direction.LengthSquared() <= 0.000001f)
        {
            return;
        }

        Vector3 normalizedDirection = direction.Normalized();
        P2PNetworkManager? network = P2PNetworkManager.Instance;
        if (network is not null && network.IsNetworkActive && !network.IsHost)
        {
            if (this is HitscanWeaponController)
            {
                network.RequestHitscanFire(GetMuzzlePosition(), normalizedDirection);
            }
            else
            {
                GD.PushWarning(
                    "This prototype currently authorizes networked hitscan only; projectile firing requires replicated projectile scenes.");
            }

            return;
        }

        FireOnAuthority(normalizedDirection);
    }

    protected abstract void FireOnAuthority(Vector3 direction);

    protected void DamageTarget(Node? collider, float amount, Vector3 impactDirection)
    {
        if (ImpactImpulse > 0.0f && impactDirection.LengthSquared() > 0.000001f)
        {
            Node? ancestor = collider;
            while (ancestor is not null)
            {
                if (ancestor is EnemyController enemy)
                {
                    enemy.ApplyImpulse(impactDirection.Normalized() * ImpactImpulse);
                    break;
                }

                ancestor = ancestor.GetParent();
            }
        }

        CombatDamageReceiverDispatcher.Dispatch(
            collider,
            new CombatDamageContext(amount, CombatDamageTypes.Physical, GetDamageSource()));
    }

    protected Vector3 GetMuzzlePosition()
    {
        return Muzzle?.GlobalPosition ?? GlobalPosition;
    }

    protected Node3D? GetOperatorOwner()
    {
        Node? current = this;
        while (current is not null)
        {
            if (current is Node3D node3D && node3D.IsInGroup("Operators"))
                return node3D;
            current = current.GetParent();
        }

        return null;
    }

    protected Node3D? GetDamageSource()
    {
        Node? current = this;
        while (current is not null)
        {
            if (current is Node3D node3D &&
                (node3D is IDamageReceiver || node3D.IsInGroup("Operators")))
            {
                return node3D;
            }

            current = current.GetParent();
        }

        return null;
    }

    protected void NotifyFired(Vector3 origin, Vector3 direction)
    {
        EmitSignal(SignalName.Fired, origin, direction);
    }

    protected Godot.Collections.Array<Rid> GetShooterCollisionRids()
    {
        Godot.Collections.Array<Rid> excluded = new();
        Node? current = this;
        while (current is not null)
        {
            if (current is CollisionObject3D collisionObject)
            {
                excluded.Add(collisionObject.GetRid());
            }

            current = current.GetParent();
        }

        return excluded;
    }
}
