using System;
using Godot;
using Sinerys.Vision.Core.Pooling;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class ProjectileWeaponController : WeaponController
{
    [Export]
    public PackedScene? ProjectileScene { get; set; }

    [Export]
    public NodePath ProjectileContainerPath { get; set; } = new("../../Entities");

    [Export]
    public float ProjectileSpeed { get; set; } = 90.0f;

    [Export(PropertyHint.Range, "0,256,1")]
    public int InitialProjectilePoolSize { get; set; } = 32;

    [Export(PropertyHint.Range, "1,10000,1")]
    public int MaximumPooledProjectiles { get; set; } = 256;

    private Node? _projectileContainer;
    private ObjectPool<ProjectileController>? _projectilePool;

    public override void _Ready()
    {
        base._Ready();
        _projectileContainer = GetNodeOrNull(ProjectileContainerPath);
        if (ProjectileScene is null || _projectileContainer is null)
        {
            throw new System.InvalidOperationException(
                "Projectile weapon requires a ProjectileScene and a valid projectile container.");
        }

        MaximumPooledProjectiles = Math.Max(1, MaximumPooledProjectiles);
        InitialProjectilePoolSize = Math.Clamp(InitialProjectilePoolSize, 0, MaximumPooledProjectiles);
        _projectilePool = new ObjectPool<ProjectileController>(
            CreatePooledProjectile,
            OnProjectileAcquired,
            OnProjectileReleased,
            InitialProjectilePoolSize,
            MaximumPooledProjectiles);
    }

    protected override void FireOnAuthority(Vector3 direction)
    {
        if (_projectilePool is null)
        {
            GD.PushError("Projectile weapon scene root must use ProjectileController.");
            return;
        }

        ProjectileController projectile = _projectilePool.Acquire();
        projectile.GlobalPosition = GetMuzzlePosition();
        Godot.Collections.Array<Rid> excludedRids = GetShooterCollisionRids();
        if (excludedRids.Count > 0)
        {
            projectile.SetOwnerRid(excludedRids[0]);
        }
        if (GetOperatorOwner() is { } owner)
            projectile.SetOwnerNode(owner);

        projectile.Speed = ProjectileSpeed;
        projectile.Damage = Damage;
        projectile.Launch(direction);
        NotifyFired(projectile.GlobalPosition, direction);
    }

    private ProjectileController CreatePooledProjectile()
    {
        if (ProjectileScene is null || _projectileContainer is null)
        {
            throw new System.InvalidOperationException(
                "Projectile scene root must use ProjectileController and have a valid container.");
        }

        Node instance = ProjectileScene.Instantiate();
        if (instance is not ProjectileController projectile)
        {
            instance.QueueFree();
            throw new System.InvalidOperationException(
                "Projectile scene root must use ProjectileController.");
        }

        _projectileContainer.AddChild(projectile);
        return projectile;
    }

    private void OnProjectileAcquired(ProjectileController projectile)
    {
        projectile.SetPoolActive(true);
        projectile.ResetForPool();
        projectile.PoolReturnHandler = ReturnProjectileToPool;
    }

    private void OnProjectileReleased(ProjectileController projectile)
    {
        projectile.PoolReturnHandler = null;
        projectile.ResetForPool();
        projectile.SetPoolActive(false);
    }

    private void ReturnProjectileToPool(ProjectileController projectile)
    {
        _projectilePool?.Release(projectile);
    }
}
