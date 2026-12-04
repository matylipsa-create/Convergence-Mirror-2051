using Godot;
using Convergence.Binders;
using Convergence.Core;

namespace ConquerOfDarkness;

[GlobalClass]
public abstract partial class WeaponController : Node3D
{
    [Export(PropertyHint.Range, "1,300,1")]
    public int MagazineSize { get; set; } = 30;

    [Export(PropertyHint.Range, "0,3000,1")]
    public int ReserveAmmo { get; private set; } = 120;

    [Export(PropertyHint.Range, "0.1,10.0,0.05")]
    public float ReloadSeconds { get; set; } = 1.5f;

    public int CurrentAmmo { get; private set; } = 30;
    public bool IsReloading { get; private set; }
    private float _reloadRemaining;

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
        CurrentAmmo = Mathf.Clamp(CurrentAmmo, 0, MagazineSize);
        ReserveAmmo = System.Math.Max(0, ReserveAmmo);
    }

    public override void _Process(double delta)
    {
        if (!IsReloading)
            return;
        _reloadRemaining -= (float)delta;
        if (_reloadRemaining <= 0.0f)
        {
            int needed = System.Math.Max(0, MagazineSize - CurrentAmmo);
            int transferred = System.Math.Min(needed, ReserveAmmo);
            CurrentAmmo += transferred;
            ReserveAmmo -= transferred;
            IsReloading = false;
        }
    }

    public bool TryReload()
    {
        if (IsReloading || CurrentAmmo >= MagazineSize || ReserveAmmo <= 0)
            return false;
        IsReloading = true;
        _reloadRemaining = ReloadSeconds;
        return true;
    }

    public bool TryAddReserveAmmo(int amount)
    {
        if (amount < 0)
            throw new System.ArgumentOutOfRangeException(nameof(amount));
        ReserveAmmo = System.Math.Min(3000, ReserveAmmo + amount);
        return amount > 0;
    }

    public void Fire(Vector3 direction)
    {
        if (IsReloading || CurrentAmmo <= 0)
            return;
        if (direction.LengthSquared() <= 0.000001f)
        {
            return;
        }
        CurrentAmmo--;

        if (GetDamageSource() is PlayerController player)
        {
            AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerAction(
                player,
                CombatPatternAction.Fire);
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
