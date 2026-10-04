using Godot;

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

    private Node? _projectileContainer;

    public override void _Ready()
    {
        base._Ready();
        _projectileContainer = GetNodeOrNull(ProjectileContainerPath);
        if (ProjectileScene is null || _projectileContainer is null)
        {
            throw new System.InvalidOperationException(
                "Projectile weapon requires a ProjectileScene and a valid projectile container.");
        }
    }

    protected override void FireOnAuthority(Vector3 direction)
    {
        if (ProjectileScene?.Instantiate() is not ProjectileController projectile ||
            _projectileContainer is null)
        {
            GD.PushError("Projectile weapon scene root must use ProjectileController.");
            return;
        }

        _projectileContainer.AddChild(projectile);
        projectile.GlobalPosition = GetMuzzlePosition();
        Godot.Collections.Array<Rid> excludedRids = GetShooterCollisionRids();
        if (excludedRids.Count > 0)
        {
            projectile.SetOwnerRid(excludedRids[0]);
        }

        projectile.Speed = ProjectileSpeed;
        projectile.Damage = Damage;
        projectile.Launch(direction);
        NotifyFired(projectile.GlobalPosition, direction);
    }
}
