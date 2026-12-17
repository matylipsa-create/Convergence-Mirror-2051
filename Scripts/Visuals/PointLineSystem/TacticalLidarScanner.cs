using System;
using Godot;
using System.Collections.Generic;

namespace Sinerys.Vision.Visuals.PointLineSystem;

[GlobalClass]
public partial class TacticalLidarScanner : Node3D
{
    private static readonly StringName LidarGroup = new("TacticalLidarScanners");
    private PointCloudRenderer? _pointRenderer;
    private RayCast3D? _sweepRay;
    private readonly List<PointInstanceData> _samples = new();
    private float _scanElapsed;
    private float _scanPhase;

    [Export(PropertyHint.Range, "1.0,100.0,0.5")]
    public float ScanRange { get; set; } = 30.0f;

    [Export(PropertyHint.Range, "0.1,10.0,0.1")]
    public float ScanIntervalSeconds { get; set; } = 1.0f;

    [Export(PropertyHint.Range, "8,512,1")]
    public int SamplesPerSweep { get; set; } = 96;

    [Export]
    public bool ScanningEnabled { get; set; } = true;

    [Export(PropertyHint.Range, "0.01,1.0,0.01")]
    public float PointSize { get; set; } = 0.12f;

    public int DetectedSurfaceCount => _pointRenderer?.PointCount ?? 0;

    public override void _Ready()
    {
        if (!float.IsFinite(ScanRange) || ScanRange <= 0.0f ||
            !float.IsFinite(ScanIntervalSeconds) || ScanIntervalSeconds <= 0.0f ||
            SamplesPerSweep is < 8 or > 512 ||
            !float.IsFinite(PointSize) || PointSize <= 0.0f)
        {
            throw new InvalidOperationException("Tactical LIDAR scan settings are invalid.");
        }

        _pointRenderer = new PointCloudRenderer
        {
            Name = "TacticalLidarPointCloud",
            MaximumInstances = SamplesPerSweep
        };
        AddChild(_pointRenderer);
        _pointRenderer.ReservePointCapacity(SamplesPerSweep);
        _samples.Capacity = SamplesPerSweep;

        _sweepRay = new RayCast3D
        {
            Name = "SweepRay",
            Enabled = true,
            CollisionMask = uint.MaxValue,
            CollideWithAreas = false,
            CollideWithBodies = true,
            HitFromInside = false
        };
        AddChild(_sweepRay);

        AddToGroup(LidarGroup);
        if (ScanningEnabled)
            Scan();
    }

    public override void _Process(double delta)
    {
        _scanElapsed += (float)delta;
        if (!ScanningEnabled || _scanElapsed < ScanIntervalSeconds)
            return;

        _scanElapsed %= ScanIntervalSeconds;
        Scan();
    }

    public void Scan()
    {
        if (_pointRenderer is null || !GodotObject.IsInstanceValid(_pointRenderer))
            throw new InvalidOperationException("Tactical LIDAR renderer is not initialized.");

        PointCloudRenderer pointRenderer = _pointRenderer
            ?? throw new InvalidOperationException("Tactical LIDAR renderer is not initialized.");
        RayCast3D sweepRay = _sweepRay
            ?? throw new InvalidOperationException("Tactical LIDAR sweep ray is not initialized.");
        _samples.Clear();
        Vector3 origin = GlobalPosition;
        float angularStep = Mathf.Tau / SamplesPerSweep;
        for (int index = 0; index < SamplesPerSweep; index++)
        {
            float angle = _scanPhase + angularStep * index;
            Vector3 direction = new(Mathf.Cos(angle), 0.0f, Mathf.Sin(angle));
            sweepRay.GlobalPosition = origin;
            sweepRay.GlobalBasis = Basis.Identity;
            sweepRay.TargetPosition = direction * ScanRange;
            sweepRay.ForceRaycastUpdate();
            if (!sweepRay.IsColliding())
                continue;

            Vector3 hitPosition = sweepRay.GetCollisionPoint();
            Vector3 localHitPosition = ToLocal(hitPosition);
            _samples.Add(new PointInstanceData(localHitPosition, Colors.Cyan, PointSize));
        }

        pointRenderer.SetPoints(_samples);
        _scanPhase = Mathf.Wrap(_scanPhase + 0.37f, 0.0f, Mathf.Tau);
    }

    public void SetExcludedCollisionObject(CollisionObject3D collisionObject)
    {
        ArgumentNullException.ThrowIfNull(collisionObject);
        if (!GodotObject.IsInstanceValid(collisionObject))
            throw new ArgumentException("LIDAR excluded object must be valid.", nameof(collisionObject));
        _sweepRay?.ClearExceptions();
        _sweepRay?.AddExceptionRid(collisionObject.GetRid());
    }
}
