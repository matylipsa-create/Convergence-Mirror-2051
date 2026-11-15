using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class HitscanWeaponController : WeaponController
{
    [Signal]
    public delegate void HitConfirmedEventHandler(Node3D target, Vector3 position);

    [Export(PropertyHint.Layers3DPhysics)]
    public uint CollisionMask { get; set; } = uint.MaxValue;

    protected override void FireOnAuthority(Vector3 direction)
    {
        Vector3 origin = GetMuzzlePosition();
        Vector3 end = origin + direction * Range;
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
            origin, end, CollisionMask, GetShooterCollisionRids());
        query.CollideWithAreas = true;

        Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.TryGetValue("collider", out Variant colliderVariant) &&
            colliderVariant.AsGodotObject() is Node collider)
        {
            DamageTarget(collider, Damage, direction);
            Node? target = collider;
            while (target is not null && target is not Node3D)
                target = target.GetParent();

            if (target is Node3D hitTarget)
                EmitSignal(SignalName.HitConfirmed, hitTarget, hit["position"].AsVector3());
        }

        NotifyFired(origin, direction);
    }
}
