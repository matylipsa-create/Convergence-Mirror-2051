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

        var samples = new List<PointInstanceData>(SamplesPerSweep);
        Vector3 origin = GlobalPosition;
        float angularStep = Mathf.Tau / SamplesPerSweep;
        for (int index = 0; index < SamplesPerSweep; index++)
        {
            float angle = _scanPhase + angularStep * index;
            Vector3 direction = new(Mathf.Cos(angle), 0.0f, Mathf.Sin(angle));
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
            samples.Add(new PointInstanceData(localHitPosition, Colors.Cyan, PointSize));
        }

        _pointRenderer.SetPoints(samples);
        _scanPhase = Mathf.Wrap(_scanPhase + 0.37f, 0.0f, Mathf.Tau);
    }

    public void SetExcludedCollisionObject(CollisionObject3D collisionObject)
    {
        ArgumentNullException.ThrowIfNull(collisionObject);
        if (!GodotObject.IsInstanceValid(collisionObject))
            throw new ArgumentException("LIDAR excluded object must be valid.", nameof(collisionObject));
        _excludedCollisionObject = collisionObject;
    }
}
