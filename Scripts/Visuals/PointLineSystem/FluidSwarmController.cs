using System;
using System.Collections.Generic;
using Godot;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class FluidSwarmController : Node3D
{
    [Export] public int MinUnits { get; private set; }
    [Export] public int MaxUnits { get; private set; } = 10000;
    [Export] public float DensityFactor { get; private set; } = 1.0f;
    [Export] public bool SplitOnImpact { get; private set; } = true;
    [Export] public float RecohereTimeSeconds { get; private set; } = 2.5f;
    [Export(PropertyHint.Range, "0,1")] public float BaseJitterIntensity { get; private set; } = 0.0f;

    private PointCloudRenderer[] _pointRenderers = Array.Empty<PointCloudRenderer>();
    private LineChainRenderer[] _lineRenderers = Array.Empty<LineChainRenderer>();
    private float _recohereElapsed;
    private float _currentDensity;
    private float _currentJitter;
    private bool _isDispersed;

    public override void _Ready()
    {
        if (MinUnits < 0 || MaxUnits < MinUnits ||
            !float.IsFinite(DensityFactor) || DensityFactor is < 0.0f or > 1.0f ||
            !float.IsFinite(RecohereTimeSeconds) || RecohereTimeSeconds <= 0.0f ||
            !float.IsFinite(BaseJitterIntensity) || BaseJitterIntensity is < 0.0f or > 1.0f)
        {
            throw new InvalidOperationException($"{nameof(FluidSwarmController)} has invalid exported settings.");
        }

        var points = new List<PointCloudRenderer>();
        var lines = new List<LineChainRenderer>();
        CollectRenderers(this, points, lines);
        _pointRenderers = points.ToArray();
        _lineRenderers = lines.ToArray();
        _currentDensity = DensityFactor;
        _currentJitter = BaseJitterIntensity;
        AddToGroup("FluidSwarms");
        ApplyRendererState();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_isDispersed)
            return;

        _recohereElapsed += (float)delta;
        if (_recohereElapsed < RecohereTimeSeconds)
            return;

        _isDispersed = false;
        _currentDensity = DensityFactor;
        _currentJitter = BaseJitterIntensity;
        ApplyRendererState();
        GD.Print($"[FluidSwarmController] {Name} se ha reagrupado.");
    }

    public void OnExplosionImpact(Vector3 impactPoint, float radius, float damage)
    {
        if (!SplitOnImpact)
            return;
        if (!IsFinite(impactPoint))
            throw new ArgumentOutOfRangeException(nameof(impactPoint));
        if (!float.IsFinite(radius) || radius <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(radius));
        if (!float.IsFinite(damage) || damage < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(damage));
        if (GlobalPosition.DistanceTo(impactPoint) > radius)
            return;

        float impactSeverity = damage / (damage + radius * 25.0f + 0.001f);
        float dispersion = Mathf.Clamp(1.0f - impactSeverity * 0.75f, 0.20f, 0.90f);
        _currentDensity = DensityFactor * dispersion;
        _currentJitter = Mathf.Clamp(BaseJitterIntensity + impactSeverity * 0.75f, 0.0f, 1.0f);
        _recohereElapsed = 0.0f;
        _isDispersed = true;
        ApplyRendererState();
    }

    private void ApplyRendererState()
    {
        foreach (PointCloudRenderer renderer in _pointRenderers)
            renderer.SetFluidSwarmState(_currentDensity, _currentJitter, MinUnits, MaxUnits);
        foreach (LineChainRenderer renderer in _lineRenderers)
            renderer.SetFluidSwarmState(_currentDensity, _currentJitter, MinUnits, MaxUnits);
    }

    private static void CollectRenderers(
        Node node,
        List<PointCloudRenderer> points,
        List<LineChainRenderer> lines)
    {
        if (node is PointCloudRenderer pointRenderer)
            points.Add(pointRenderer);
        else if (node is LineChainRenderer lineRenderer)
            lines.Add(lineRenderer);

        foreach (Node child in node.GetChildren())
            CollectRenderers(child, points, lines);
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
