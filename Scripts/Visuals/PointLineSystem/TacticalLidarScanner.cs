using System;
using Godot;
using System.Collections.Generic;

namespace Sinerys.Vision.Visuals.PointLineSystem;

[GlobalClass]
public partial class TacticalLidarScanner : Node3D
{
    private static readonly StringName LidarGroup = new("TacticalLidarScanners");
    private PointCloudRenderer? _pointRenderer;
    private CollisionObject3D? _excludedCollisionObject;
    private Vector2[] _baseDirections = Array.Empty<Vector2>();
    private readonly List<PointInstanceData> _sampleBuffer = new();
    private float _scanElapsed;
    private float _scanPhase;

    [Export(PropertyHint.Range, "1.0,100.0,0.5")]
    public float ScanRange { get; set; } = 30.0f;

    [Export(PropertyHint.Range, "0.1,10.0,0.1")]
    public float ScanIntervalSeconds { get; set; } = 1.0f;

    [Export(PropertyHint.Range, "8,512,1")]
    public int SamplesPerSweep { get; set; } = 96;

    [Export(PropertyHint.Range, "8,512,1")]
    public int MediumQualitySamples { get; set; } = 48;

    [Export(PropertyHint.Range, "8,512,1")]
    public int LowQualitySamples { get; set; } = 16;

    [Export(PropertyHint.Range, "1.0,250.0,1.0")]
    public float HighQualityDistance { get; set; } = 20.0f;

    [Export(PropertyHint.Range, "1.0,500.0,1.0")]
    public float MediumQualityDistance { get; set; } = 60.0f;

    [Export(PropertyHint.Range, "0.1,10.0,0.1")]
    public float MediumQualityIntervalSeconds { get; set; } = 1.5f;

    [Export(PropertyHint.Range, "0.1,10.0,0.1")]
    public float LowQualityIntervalSeconds { get; set; } = 2.0f;

    [Export]
    public bool ScanningEnabled { get; set; } = true;

    [Export(PropertyHint.Range, "0.01,1.0,0.01")]
    public float PointSize { get; set; } = 0.12f;

    public int DetectedSurfaceCount => _pointRenderer?.PointCount ?? 0;
    public int CurrentSampleBudget { get; private set; }

    public override void _Ready()
    {
        if (!float.IsFinite(ScanRange) || ScanRange <= 0.0f ||
            !float.IsFinite(ScanIntervalSeconds) || ScanIntervalSeconds <= 0.0f ||
            SamplesPerSweep is < 8 or > 512 ||
            LowQualitySamples is < 8 or > 512 ||
            MediumQualitySamples is < 8 or > 512 ||
            LowQualitySamples > MediumQualitySamples ||
            MediumQualitySamples > SamplesPerSweep ||
            !float.IsFinite(HighQualityDistance) || HighQualityDistance <= 0.0f ||
            !float.IsFinite(MediumQualityDistance) || MediumQualityDistance <= HighQualityDistance ||
            !float.IsFinite(MediumQualityIntervalSeconds) || MediumQualityIntervalSeconds <= 0.0f ||
            !float.IsFinite(LowQualityIntervalSeconds) || LowQualityIntervalSeconds <= 0.0f ||
            !float.IsFinite(PointSize) || PointSize <= 0.0f)
        {
            throw new InvalidOperationException("Tactical LIDAR scan settings are invalid.");
        }

        _baseDirections = new Vector2[SamplesPerSweep];
        float angularStep = Mathf.Tau / SamplesPerSweep;
        for (int index = 0; index < _baseDirections.Length; index++)
        {
            float angle = angularStep * index;
            _baseDirections[index] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        _sampleBuffer.Capacity = SamplesPerSweep;
        _pointRenderer = new PointCloudRenderer
        {
            Name = "TacticalLidarPointCloud",
            MaximumInstances = SamplesPerSweep
        };
        AddChild(_pointRenderer);
        AddToGroup(LidarGroup);
        if (ScanningEnabled)
            Scan();
    }

    public override void _Process(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0.0)
            throw new ArgumentOutOfRangeException(nameof(delta), "LIDAR delta must be finite and non-negative.");
        if (!ScanningEnabled)
            return;

        float interval = GetCurrentScanInterval();
        _scanElapsed += (float)delta;
        if (_scanElapsed < interval)
            return;

        _scanElapsed %= interval;
        Scan();
    }

    public void Scan()
    {
        if (_pointRenderer is null || !GodotObject.IsInstanceValid(_pointRenderer))
            throw new InvalidOperationException("Tactical LIDAR renderer is not initialized.");

        CurrentSampleBudget = GetSampleBudget(GetCurrentCameraDistance());
        _sampleBuffer.Clear();
        Vector3 origin = GlobalPosition;
        float phaseCos = Mathf.Cos(_scanPhase);
        float phaseSin = Mathf.Sin(_scanPhase);
        for (int index = 0; index < CurrentSampleBudget; index++)
        {
            int directionIndex = Mathf.Min(
                _baseDirections.Length - 1,
                Mathf.RoundToInt(index * (float)SamplesPerSweep / CurrentSampleBudget));
            Vector2 baseDirection = _baseDirections[directionIndex];
            Vector3 direction = new(
                baseDirection.X * phaseCos - baseDirection.Y * phaseSin,
                0.0f,
                baseDirection.X * phaseSin + baseDirection.Y * phaseCos);
            Vector3 endpoint = origin + direction * ScanRange;
            var query = PhysicsRayQueryParameters3D.Create(origin, endpoint);
            query.CollisionMask = uint.MaxValue;
            query.CollideWithAreas = false;
            query.CollideWithBodies = true;
            if (_excludedCollisionObject is { } excluded &&
                GodotObject.IsInstanceValid(excluded))
                query.Exclude = new Godot.Collections.Array<Rid> { excluded.GetRid() };
            Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
            if (hit.Count == 0 || hit["position"].VariantType != Variant.Type.Vector3)
                continue;

            Vector3 hitPosition = hit["position"].AsVector3();
            Vector3 localHitPosition = ToLocal(hitPosition);
            _sampleBuffer.Add(new PointInstanceData(localHitPosition, Colors.Cyan, PointSize));
        }

        _pointRenderer.SetPoints(_sampleBuffer);
        _scanPhase = Mathf.Wrap(_scanPhase + 0.37f, 0.0f, Mathf.Tau);
    }

    public int GetSampleBudget(float cameraDistance)
    {
        if (!float.IsFinite(cameraDistance) || cameraDistance < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(cameraDistance));
        if (cameraDistance <= HighQualityDistance)
            return SamplesPerSweep;
        return cameraDistance <= MediumQualityDistance
            ? MediumQualitySamples
            : LowQualitySamples;
    }

    public void SetExcludedCollisionObject(CollisionObject3D collisionObject)
    {
        ArgumentNullException.ThrowIfNull(collisionObject);
        if (!GodotObject.IsInstanceValid(collisionObject))
            throw new ArgumentException("LIDAR excluded object must be valid.", nameof(collisionObject));
        _excludedCollisionObject = collisionObject;
    }

    private float GetCurrentCameraDistance()
    {
        Camera3D? camera = GetViewport().GetCamera3D();
        return camera is null || !GodotObject.IsInstanceValid(camera)
            ? 0.0f
            : GlobalPosition.DistanceTo(camera.GlobalPosition);
    }

    private float GetCurrentScanInterval()
    {
        Camera3D? camera = GetViewport().GetCamera3D();
        if (camera is null || !GodotObject.IsInstanceValid(camera))
            return ScanIntervalSeconds;

        float distance = GlobalPosition.DistanceTo(camera.GlobalPosition);
        if (distance <= HighQualityDistance)
            return ScanIntervalSeconds;
        return distance <= MediumQualityDistance
            ? MediumQualityIntervalSeconds
            : LowQualityIntervalSeconds;
    }
}
