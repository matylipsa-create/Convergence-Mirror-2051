using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class IKChain : Node3D
{
    private const int MinimumSegments = 3;
    private const int MaximumSegments = 10;

    [Export(PropertyHint.Range, "3,10,1")]
    public int SegmentCount { get; set; } = 6;

    [Export(PropertyHint.Range, "0.05,10.0,0.05")]
    public float SegmentLength { get; set; } = 0.5f;

    [Export(PropertyHint.Range, "1,32,1")]
    public int SolverIterations { get; set; } = 12;

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float CollisionClearance { get; set; } = 0.08f;

    [Export(PropertyHint.Layers3DPhysics)]
    public uint CollisionMask { get; set; } = 1;

    [Export]
    public Node3D? TargetNode { get; set; }

    [Export]
    public PackedScene? SegmentVisualScene { get; set; }

    private Vector3[] _jointPositions = Array.Empty<Vector3>();
    private Node3D[] _segmentVisuals = Array.Empty<Node3D>();
    private Vector3 _smoothedTarget;
    private bool _hasSmoothedTarget;

    public int JointCount => _jointPositions.Length;

    public Vector3 GetJointGlobalPosition(int index)
    {
        if ((uint)index >= (uint)_jointPositions.Length)
            throw new ArgumentOutOfRangeException(nameof(index));

        return _jointPositions[index];
    }

    public override void _Ready()
    {
        SegmentCount = Mathf.Clamp(SegmentCount, MinimumSegments, MaximumSegments);
        SegmentLength = Mathf.Max(0.05f, SegmentLength);
        SolverIterations = Mathf.Clamp(SolverIterations, 1, 32);
        _jointPositions = new Vector3[SegmentCount + 1];
        _segmentVisuals = new Node3D[SegmentCount];

        Vector3 origin = GlobalPosition;
        for (int index = 0; index < _jointPositions.Length; index++)
            _jointPositions[index] = origin + Vector3.Back * (SegmentLength * index);

        for (int index = 0; index < _segmentVisuals.Length; index++)
        {
            if (SegmentVisualScene?.Instantiate() is not Node3D visual)
                continue;

            AddChild(visual);
            _segmentVisuals[index] = visual;
        }

        UpdateVisuals();
    }

    public override void _Process(double delta)
    {
        if (TargetNode is not null && GodotObject.IsInstanceValid(TargetNode))
            FollowTarget(TargetNode.GlobalPosition, (float)delta);
    }

    public void FollowTarget(Vector3 target, float lag)
    {
        if (!IsInsideTree())
            throw new InvalidOperationException("IKChain must be inside the scene tree before solving.");
        if (!IsFinite(target))
            throw new ArgumentOutOfRangeException(nameof(target), "Target coordinates must be finite.");
        if (!float.IsFinite(lag) || lag < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(lag), "Lag must be finite and non-negative.");

        if (_jointPositions.Length != SegmentCount + 1)
        {
            SegmentCount = Mathf.Clamp(SegmentCount, MinimumSegments, MaximumSegments);
            _jointPositions = new Vector3[SegmentCount + 1];
            _segmentVisuals = new Node3D[SegmentCount];
            _hasSmoothedTarget = false;
        }

        Vector3 root = GlobalPosition;
        if (!_hasSmoothedTarget)
        {
            _smoothedTarget = _jointPositions[^1];
            _hasSmoothedTarget = true;
        }

        float blend = lag <= 0.0f ? 1.0f : 1.0f - Mathf.Exp(-lag);
        _smoothedTarget = _smoothedTarget.Lerp(target, blend);
        Vector3 solvedTarget = _smoothedTarget;
        float totalLength = SegmentCount * SegmentLength;
        if (root.DistanceSquaredTo(solvedTarget) >= totalLength * totalLength)
        {
            Vector3 direction = (solvedTarget - root).Normalized();
            for (int index = 0; index <= SegmentCount; index++)
                _jointPositions[index] = root + direction * (SegmentLength * index);
        }
        else
        {
            SolveReachableTarget(root, solvedTarget);
        }

        ResolveObstacles(root);
        UpdateVisuals();
    }

    private void SolveReachableTarget(Vector3 root, Vector3 target)
    {
        _jointPositions[0] = root;
        for (int index = 1; index <= SegmentCount; index++)
        {
            Vector3 direction = (_jointPositions[index] - _jointPositions[index - 1]).Normalized();
            if (direction.LengthSquared() < 0.0001f)
                direction = Vector3.Back;
            _jointPositions[index] = _jointPositions[index - 1] + direction * SegmentLength;
        }

        for (int iteration = 0; iteration < SolverIterations; iteration++)
        {
            _jointPositions[^1] = target;
            for (int index = SegmentCount - 1; index >= 0; index--)
            {
                Vector3 direction = (_jointPositions[index] - _jointPositions[index + 1]).Normalized();
                if (direction.LengthSquared() < 0.0001f)
                    direction = Vector3.Forward;
                _jointPositions[index] = _jointPositions[index + 1] + direction * SegmentLength;
            }

            _jointPositions[0] = root;
            for (int index = 1; index <= SegmentCount; index++)
            {
                Vector3 direction = (_jointPositions[index] - _jointPositions[index - 1]).Normalized();
                if (direction.LengthSquared() < 0.0001f)
                    direction = Vector3.Back;
                _jointPositions[index] = _jointPositions[index - 1] + direction * SegmentLength;
            }

            if (_jointPositions[^1].DistanceSquaredTo(target) <= 0.0001f)
                break;
        }
    }

    private void ResolveObstacles(Vector3 root)
    {
        if (CollisionMask == 0 || GetWorld3D() is null)
            return;

        World3D world = GetWorld3D();
        for (int index = 1; index <= SegmentCount; index++)
        {
            Vector3 from = _jointPositions[index - 1];
            Vector3 to = _jointPositions[index];
            PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(from, to, CollisionMask);
            Godot.Collections.Dictionary hit = world.DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0 || !hit.TryGetValue("position", out Variant hitPosition))
                continue;

            Vector3 safePoint = hitPosition.AsVector3();
            Vector3 normal = Vector3.Zero;
            if (hit.TryGetValue("normal", out Variant hitNormal))
            {
                normal = hitNormal.AsVector3();
                safePoint += normal * CollisionClearance;
            }
            _jointPositions[index] = safePoint;

            Vector3 direction = normal;
            if (direction.LengthSquared() < 0.0001f)
                direction = (to - from).Normalized();
            if (direction.LengthSquared() < 0.0001f)
                direction = Vector3.Back;
            for (int following = index + 1; following <= SegmentCount; following++)
                _jointPositions[following] = _jointPositions[following - 1] + direction * SegmentLength;
        }

        _jointPositions[0] = root;
    }

    private void UpdateVisuals()
    {
        for (int index = 0; index < _segmentVisuals.Length; index++)
        {
            Node3D visual = _segmentVisuals[index];
            if (visual is null || !GodotObject.IsInstanceValid(visual))
                continue;

            Vector3 start = _jointPositions[index];
            Vector3 end = _jointPositions[index + 1];
            Vector3 direction = end - start;
            visual.GlobalPosition = (start + end) * 0.5f;
            if (direction.LengthSquared() > 0.0001f)
                visual.LookAt(end, Vector3.Up);
        }
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
