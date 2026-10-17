using System;
using Godot;

namespace ConquerOfDarkness.Physics;

[GlobalClass]
public partial class KleinSpaceBreachSystem : Node3D
{
    [Signal]
    public delegate void BreachStateChangedEventHandler(bool isActive);

    [Export]
    public NodePath ExitAnchorPath { get; set; } = new("../KleinExit");

    [Export]
    public Shape3D? ValidationShape { get; set; }

    [Export(PropertyHint.Range, "0.1,300,0.1")]
    public float BreachDurationSeconds { get; set; } = 5.0f;

    private Node3D? _exitAnchor;
    private float _remainingSeconds;

    public bool IsBreachActive { get; private set; }

    public override void _Ready()
    {
        _exitAnchor = GetNodeOrNull<Node3D>(ExitAnchorPath);
        if (!float.IsFinite(BreachDurationSeconds) || BreachDurationSeconds <= 0.0f)
            throw new InvalidOperationException("Klein breach duration must be finite and positive.");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsBreachActive || !HasAuthority())
            return;
        if (!double.IsFinite(delta) || delta < 0.0)
            throw new InvalidOperationException("Klein breach received invalid simulation time.");

        _remainingSeconds = Mathf.Max(0.0f, _remainingSeconds - (float)delta);
        if (_remainingSeconds <= 0.0f)
            CloseBreach();
    }

    public void OpenBreach()
    {
        if (!HasAuthority())
            throw new InvalidOperationException("Only the host may open a Klein breach.");
        if (_exitAnchor is null || !GodotObject.IsInstanceValid(_exitAnchor) ||
            !_exitAnchor.IsInsideTree())
        {
            throw new InvalidOperationException(
                $"{nameof(KleinSpaceBreachSystem)} requires a valid paired exit anchor.");
        }
        if (!float.IsFinite(BreachDurationSeconds) || BreachDurationSeconds <= 0.0f)
            throw new InvalidOperationException("Klein breach duration must be finite and positive.");

        _remainingSeconds = BreachDurationSeconds;
        IsBreachActive = true;
        EmitSignal(SignalName.BreachStateChanged, true);
    }

    public void CloseBreach()
    {
        if (!HasAuthority())
            throw new InvalidOperationException("Only the host may close a Klein breach.");
        if (!IsBreachActive)
            return;

        IsBreachActive = false;
        _remainingSeconds = 0.0f;
        EmitSignal(SignalName.BreachStateChanged, false);
    }

    public bool TryTeleport(Node3D actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (!HasAuthority() || !IsBreachActive ||
            !GodotObject.IsInstanceValid(actor) || !actor.IsInsideTree() ||
            _exitAnchor is null || !GodotObject.IsInstanceValid(_exitAnchor) ||
            !IsFinite(_exitAnchor.GlobalPosition) || ValidationShape is null ||
            actor is not CollisionObject3D collisionObject ||
            FindCollisionShape(actor) is not { Shape: not null } collisionShape)
        {
            return false;
        }

        Transform3D actorTransform = actor.GlobalTransform;
        Transform3D shapeLocalTransform = actorTransform.AffineInverse() *
            collisionShape.GlobalTransform;
        Transform3D destinationTransform = new(actor.GlobalBasis, _exitAnchor.GlobalPosition);
        Transform3D queryTransform = destinationTransform * shapeLocalTransform;
        PhysicsShapeQueryParameters3D query = new()
        {
            Shape = ValidationShape,
            Transform = queryTransform,
            CollisionMask = uint.MaxValue,
            CollideWithAreas = false,
            CollideWithBodies = true
        };
        query.Exclude = new Godot.Collections.Array<Rid> { collisionObject.GetRid() };

        if (GetWorld3D().DirectSpaceState.IntersectShape(query, 1).Count > 0)
            return false;

        actor.GlobalPosition = _exitAnchor.GlobalPosition;
        return true;
    }

    private static CollisionShape3D? FindCollisionShape(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            if (child is CollisionShape3D collisionShape)
                return collisionShape;

            CollisionShape3D? nested = FindCollisionShape(child);
            if (nested is not null)
                return nested;
        }

        return null;
    }

    private static bool HasAuthority()
    {
        P2PNetworkManager? network = P2PNetworkManager.Instance;
        return network is null || !network.IsNetworkActive || network.IsHost;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
