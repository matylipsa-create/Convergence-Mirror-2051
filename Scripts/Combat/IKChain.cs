using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class IKChain : Node3D
{
    private const int MinimumSegments = 3;
    private const int MaximumSegments = 10;
    private const int MaxNewtonIterations = 8;
    private const float ArcAngleEpsilon = 1e-6f;
    private const float PositionEpsilon = 1e-4f;
    private const float PositionEpsilonSquared = PositionEpsilon * PositionEpsilon;

    [Export(PropertyHint.Range, "3,10,1")]
    public int SegmentCount { get; set; } = 6;

    [Export(PropertyHint.Range, "0.05,10.0,0.05")]
    public float SegmentLength { get; set; } = 0.5f;

    [Export(PropertyHint.Range, "1,32,1")]
    public int SolverIterations { get; set; } = 12;

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float CollisionClearance { get; set; } = 0.08f;

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float SpiralTwistStrength { get; set; } = 0.12f;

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
    private PhysicsRayQueryParameters3D? _cachedRayQuery;
    private Vector3 _cachedPerp;
    private Vector3 _cachedThirdAxis;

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

        if (CollisionMask != 0)
            _cachedRayQuery = PhysicsRayQueryParameters3D.Create(
                Vector3.Zero, Vector3.Zero, CollisionMask);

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
            if (CollisionMask != 0 && _cachedRayQuery is null)
                _cachedRayQuery = PhysicsRayQueryParameters3D.Create(
                    Vector3.Zero, Vector3.Zero, CollisionMask);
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
        float distanceSquared = root.DistanceSquaredTo(solvedTarget);

        if (distanceSquared >= totalLength * totalLength)
        {
            Vector3 direction = distanceSquared > PositionEpsilonSquared
                ? (solvedTarget - root) / Mathf.Sqrt(distanceSquared)
                : Vector3.Back;
            for (int index = 0; index <= SegmentCount; index++)
                _jointPositions[index] = root + direction * (SegmentLength * index);
        }
        else
        {
            SolveGoldenSpiral(root, solvedTarget, totalLength);
        }

        ResolveObstacles(root);
        UpdateVisuals();
    }

    /// <summary>
    /// Analytic O(n) solver: distributes joints along a circular arc whose
    /// radius is derived from the chord-to-arc ratio via Newton-Raphson,
    /// then applies a golden-angle spiral twist for organic curvature.
    /// Replaces the iterative FABRIK solver (was O(n * SolverIterations)).
    /// </summary>
    private void SolveGoldenSpiral(Vector3 root, Vector3 target, float totalLength)
    {
        int n = SegmentCount;
        float L = SegmentLength;
        float D = (target - root).Length();
        _jointPositions[0] = root;

        if (D < PositionEpsilon)
        {
            SolveCoiledSpiral(root, n, L);
            return;
        }

        Vector3 forward = (target - root) / D;

        Vector3 perp = Vector3.Up.Cross(forward);
        if (perp.LengthSquared() < PositionEpsilonSquared)
            perp = Vector3.Right.Cross(forward);
        perp = perp.Normalized();
        _cachedPerp = perp;
        _cachedThirdAxis = forward.Cross(perp).Normalized();

        float ratio = D / totalLength;
        float theta = SolveArcAngle(ratio);
        float R = totalLength / Mathf.Max(theta, 0.0001f);
        float halfTheta = theta * 0.5f;
        float h = R * Mathf.Cos(halfTheta);
        Vector3 center = root + forward * (D * 0.5f) - perp * h;
        float angleRoot = Mathf.Atan2(h, -D * 0.5f);

        for (int i = 1; i <= n; i++)
        {
            float t = (float)i / n;
            float phi = t * theta;
            float angle = angleRoot + phi;

            float cosAngle = Mathf.Cos(angle);
            float sinAngle = Mathf.Sin(angle);

            Vector3 perpTwisted = perp;
            if (SpiralTwistStrength > 0.0f && i < n)
            {
                float twistFade = Mathf.Sin(Mathf.Pi * t);
                float twist = SentraFastMath.GoldenAngle * i * twistFade * SpiralTwistStrength;
                float twistSin, twistCos;
                SentraFastMath.SinCosLut(twist, out twistSin, out twistCos);
                perpTwisted = perp * twistCos + _cachedThirdAxis * twistSin;
            }

            _jointPositions[i] = center + R * (cosAngle * forward + sinAngle * perpTwisted);
        }

        _jointPositions[n] = target;
    }

    /// <summary>
    /// When the target coincides with the root, coil the chain into a
    /// Fibonacci golden spiral with shrinking radii (1/φ per turn).
    /// </summary>
    private void SolveCoiledSpiral(Vector3 root, int n, float L)
    {
        Vector3 up = Mathf.Abs(Vector3.Up.Dot(Vector3.Back)) > 0.99f
            ? Vector3.Right : Vector3.Up;
        Vector3 sideways = Vector3.Back.Cross(up).Normalized();

        for (int i = 1; i <= n; i++)
        {
            float t = (float)i / n;
            float angle = t * Mathf.Tau;
            float radius = L * SentraFastMath.InverseGoldenRatio * (1.0f - t * 0.4f);
            float sinT = SentraFastMath.SinLut(t * Mathf.Pi * 0.5f);
            _jointPositions[i] = root +
                up * (Mathf.Cos(angle) * radius * sinT) +
                sideways * (Mathf.Sin(angle) * radius * sinT) +
                Vector3.Back * (L * i * SentraFastMath.InverseGoldenRatio);
        }
    }

    /// <summary>
    /// Newton-Raphson solver for the circular arc angle θ given the
    /// chord-to-arc-length ratio r = D/S.
    /// Equation: 2·sin(θ/2) − r·θ = 0
    /// Derivative: cos(θ/2) − r
    /// Converges in 3–5 iterations from initial guess θ₀ = π(1 − r).
    /// </summary>
    private float SolveArcAngle(float ratio)
    {
        ratio = Mathf.Clamp(ratio, 0.001f, 0.9999f);
        float theta = Mathf.Pi * (1.0f - ratio);
        int maxIterations = Mathf.Clamp(SolverIterations, 3, MaxNewtonIterations);

        for (int iter = 0; iter < maxIterations; iter++)
        {
            float halfTheta = theta * 0.5f;
            float f = 2.0f * Mathf.Sin(halfTheta) - ratio * theta;
            float fp = Mathf.Cos(halfTheta) - ratio;
            if (Mathf.Abs(fp) < ArcAngleEpsilon)
                break;
            float delta = f / fp;
            theta -= delta;
            if (Mathf.Abs(delta) < ArcAngleEpsilon)
                break;
        }

        return Mathf.Clamp(theta, 0.001f, Mathf.Pi * 1.99f);
    }

    private void ResolveObstacles(Vector3 root)
    {
        if (CollisionMask == 0 || GetWorld3D() is null || _cachedRayQuery is null)
            return;

        World3D world = GetWorld3D();
        _cachedRayQuery.CollisionMask = CollisionMask;

        for (int index = 1; index <= SegmentCount; index++)
        {
            Vector3 from = _jointPositions[index - 1];
            Vector3 to = _jointPositions[index];
            _cachedRayQuery.From = from;
            _cachedRayQuery.To = to;

            Godot.Collections.Dictionary hit = world.DirectSpaceState.IntersectRay(_cachedRayQuery);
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
            if (direction.LengthSquared() < PositionEpsilonSquared)
                direction = (to - from).Normalized();
            if (direction.LengthSquared() < PositionEpsilonSquared)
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
            if (direction.LengthSquared() > PositionEpsilonSquared)
                visual.LookAt(end, Vector3.Up);
        }
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
