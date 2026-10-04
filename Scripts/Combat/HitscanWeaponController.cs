using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class HitscanWeaponController : WeaponController
{
    [Export(PropertyHint.Layers3DPhysics)]
    public uint CollisionMask { get; set; } = uint.MaxValue;

    protected override void FireOnAuthority(Vector3 direction)
    {
        Vector3 origin = GetMuzzlePosition();
        Vector3 end = origin + direction * Range;
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
            origin, end, CollisionMask, GetShooterCollisionRids());
        query.CollideWithAreas = true;

        if (GetWorld3D().DirectSpaceState.IntersectRay(query).TryGetValue(
                "collider", out Variant colliderVariant) &&
            colliderVariant.AsGodotObject() is Node collider)
        {
            DamageTarget(collider, Damage);
        }

        NotifyFired(origin, direction);
    }
}
