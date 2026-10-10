using System;
using System.Collections.Generic;
using ConquerOfDarkness.Data.DTOs;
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
    private float _lodRefreshElapsed;
    private float _currentDensity;
    private float _currentJitter;
    private float _lodDensityScale = 1.0f;
    private float _performanceDensityScale = 1.0f;
    private FluidSwarmConfigDto _config = null!;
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

        _config = new SpecializedDataMasterLoader().LoadFluidSwarmConfig();
        RecohereTimeSeconds = _config.RecohereDelaySeconds;
        var points = new List<PointCloudRenderer>();
        var lines = new List<LineChainRenderer>();
        CollectRenderers(this, points, lines);
        if (points.Count + lines.Count > 2)
        {
            throw new InvalidOperationException(
                $"{nameof(FluidSwarmController)} supports at most two MultiMesh renderers " +
                "to keep the swarm draw-call budget bounded.");
        }
        _pointRenderers = points.ToArray();
        _lineRenderers = lines.ToArray();
        _currentDensity = DensityFactor;
        _currentJitter = BaseJitterIntensity;
        foreach (PointCloudRenderer renderer in _pointRenderers)
            renderer.VisibilityRangeEnd = _config.MaximumRenderDistanceMeters;
        foreach (LineChainRenderer renderer in _lineRenderers)
            renderer.VisibilityRangeEnd = _config.MaximumRenderDistanceMeters;
        AddToGroup("FluidSwarms");
        ApplyRendererState();
    }

    public override void _PhysicsProcess(double delta)
    {
        float deltaSeconds = (float)delta;
        _lodRefreshElapsed += deltaSeconds;
        if (_lodRefreshElapsed >= 0.5f)
        {
            _lodRefreshElapsed -= 0.5f;
            RefreshDistanceLod();
        }

        if (!_isDispersed)
            return;

        _recohereElapsed += deltaSeconds;
        if (_recohereElapsed < RecohereTimeSeconds)
            return;

        _currentDensity = Mathf.MoveToward(
            _currentDensity,
            DensityFactor,
            _config.CohesionSpeed * deltaSeconds);
        _currentJitter = Mathf.MoveToward(
            _currentJitter,
            BaseJitterIntensity,
            _config.CohesionSpeed * deltaSeconds);
        ApplyRendererState();
        if (Mathf.IsEqualApprox(_currentDensity, DensityFactor) &&
            Mathf.IsEqualApprox(_currentJitter, BaseJitterIntensity))
        {
            _isDispersed = false;
            GD.Print($"[FluidSwarmController] {Name} se ha reagrupado.");
        }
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
        float dispersion = Mathf.Clamp(
            1.0f - impactSeverity * _config.ExplosionDispersion,
            0.20f,
            0.90f);
        _currentDensity = DensityFactor * dispersion;
        _currentJitter = Mathf.Clamp(BaseJitterIntensity + impactSeverity * 0.75f, 0.0f, 1.0f);
        _recohereElapsed = 0.0f;
        _isDispersed = true;
        ApplyRendererState();
    }

    public void SetPerformanceDensityScale(float scale)
    {
        if (!float.IsFinite(scale) || scale is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(scale));
        if (Mathf.IsEqualApprox(_performanceDensityScale, scale))
            return;

        _performanceDensityScale = scale;
        ApplyRendererState();
    }

    private void ApplyRendererState()
    {
        float effectiveDensity = Mathf.Clamp(
            _currentDensity * _lodDensityScale * _performanceDensityScale,
            0.0f,
            1.0f);
        foreach (PointCloudRenderer renderer in _pointRenderers)
            renderer.SetFluidSwarmState(effectiveDensity, _currentJitter, MinUnits, MaxUnits);
        foreach (LineChainRenderer renderer in _lineRenderers)
            renderer.SetFluidSwarmState(effectiveDensity, _currentJitter, MinUnits, MaxUnits);
    }

    private void RefreshDistanceLod()
    {
        Camera3D? camera = GetViewport().GetCamera3D();
        if (camera is null)
            return;

        float distanceSquared = GlobalPosition.DistanceSquaredTo(camera.GlobalPosition);
        float lodScale = distanceSquared >= _config.LodDistanceMeters * _config.LodDistanceMeters
            ? _config.FarLodDensityMultiplier
            : 1.0f;
        if (Mathf.IsEqualApprox(_lodDensityScale, lodScale))
            return;

        _lodDensityScale = lodScale;
        ApplyRendererState();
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
