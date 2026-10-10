using System;
using System.IO;
using Godot;

namespace Sinerys.Vision.Visuals.PointLineSystem;

[GlobalClass]
public partial class PointCloudRenderer : MultiMeshInstance3D
{
    private const int DefaultMaximumInstances = 10_000;
    private MultiMesh? _pointInstances;
    private ShaderMaterial? _pointMaterial;
    private PointInstanceData[] _points = Array.Empty<PointInstanceData>();
    private int _styleMode;
    private float _fluidDensity = 1.0f;
    private int _minimumFluidInstances;
    private int _maximumFluidInstances = int.MaxValue;

    [Export(PropertyHint.Range, "0.001,10.0,0.001")]
    public float DefaultPointSize { get; set; } = 0.1f;

    [Export]
    public Shader? PointShader { get; set; }

    [Export(PropertyHint.Range, "1,100000,1")]
    public int MaximumInstances { get; set; } = DefaultMaximumInstances;

    public int PointCount => _points.Length;

    public override void _Ready()
    {
        ValidateSettings();
        SetupMultiMesh();
        AddToGroup("PointLineRenderers");
    }

    public void LoadFromJson(string jsonPath)
    {
        try
        {
            PointLineData data = PointLineData.Load(jsonPath, DefaultPointSize, 0.05f);
            SetPoints(data.Points);
        }
        catch (Exception exception) when (exception is ArgumentException or
            InvalidDataException or System.IO.IOException or System.Text.Json.JsonException)
        {
            GD.PushError($"PointCloudRenderer could not load '{jsonPath}': {exception.Message}");
            throw;
        }
    }

    public void SetPoints(System.Collections.Generic.IReadOnlyList<PointInstanceData> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count > MaximumInstances)
            throw new ArgumentOutOfRangeException(nameof(points), $"Point count exceeds {MaximumInstances}.");

        var validated = new PointInstanceData[points.Count];
        for (int index = 0; index < points.Count; index++)
        {
            PointInstanceData point = points[index];
            if (!IsFinite(point.Position) || !float.IsFinite(point.Size) || point.Size <= 0.0f)
                throw new ArgumentException($"Point {index} has invalid position or size.", nameof(points));
            validated[index] = point;
        }

        _points = validated;
        if (_pointInstances is not null)
            ApplyPoints();
    }

    public void SetStyleMode(int styleMode)
    {
        if (styleMode is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(styleMode));

        _styleMode = styleMode;
        _pointMaterial?.SetShaderParameter("style_mode", styleMode);
    }

    public void SetVisualInstabilityFactor(float factor)
    {
        if (!float.IsFinite(factor) || factor is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(factor));

        _pointMaterial?.SetShaderParameter("breach_instability", factor);
    }

    public void SetGravitationalLens(Vector3 center, float radius, float strength)
    {
        if (!float.IsFinite(radius) || radius <= 0.0f ||
            !float.IsFinite(strength) || strength is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(radius));
        _pointMaterial?.SetShaderParameter("gravitational_lens_center", center);
        _pointMaterial?.SetShaderParameter("gravitational_lens_radius", radius);
        _pointMaterial?.SetShaderParameter("gravitational_lens_strength", strength);
    }

    public void SetFluidSwarmState(float density, float jitterIntensity, int minimumInstances, int maximumInstances)
    {
        ValidateFluidState(density, jitterIntensity, minimumInstances, maximumInstances);
        _fluidDensity = density;
        _minimumFluidInstances = minimumInstances;
        _maximumFluidInstances = maximumInstances;
        if (_pointInstances is not null)
            _pointInstances.VisibleInstanceCount = GetVisibleInstanceCount();
        _pointMaterial?.SetShaderParameter("swarm_density", density);
        _pointMaterial?.SetShaderParameter("wireframe_jitter_intensity", jitterIntensity);
    }

    public void SetAberrationRendering(float instability, Color emissionColor)
        => SetVisualParameters(instability, emissionColor);

    public void SetVisualParameters(float instability, Color emissionColor)
    {
        SetVisualInstabilityFactor(instability);
        _pointMaterial?.SetShaderParameter("base_color", emissionColor);
        _pointMaterial?.SetShaderParameter("emission_strength", 1.0f);
    }

    public long GetEstimatedInstanceBufferBytes() => (long)PointCount * 64;

    private void SetupMultiMesh()
    {
        _pointMaterial = CreateMaterial();
        _pointInstances = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = PointLineMeshLibrary.GetUnitQuad(),
            InstanceCount = 0
        };
        _pointMaterial.SetShaderParameter("style_mode", _styleMode);
        _pointMaterial.SetShaderParameter("swarm_density", _fluidDensity);
        Multimesh = _pointInstances;
        MaterialOverride = _pointMaterial;
        ApplyPoints();
    }

    private ShaderMaterial CreateMaterial()
    {
        Shader shader = PointShader ?? PointLineShaderLibrary.LoadUnifiedShader();

        return new ShaderMaterial
        {
            Shader = shader,
            ResourceLocalToScene = true
        };
    }

    private void ApplyPoints()
    {
        if (_pointInstances is null)
            return;

        _pointInstances.InstanceCount = _points.Length;
        _pointInstances.VisibleInstanceCount = GetVisibleInstanceCount();
        for (int index = 0; index < _points.Length; index++)
        {
            PointInstanceData point = _points[index];
            var basis = Basis.Identity.Scaled(Vector3.One * point.Size);
            _pointInstances.SetInstanceTransform(index, new Transform3D(basis, point.Position));
            _pointInstances.SetInstanceColor(index, point.Color);
        }
    }

    private void ValidateSettings()
    {
        if (!float.IsFinite(DefaultPointSize) || DefaultPointSize <= 0.0f)
            throw new InvalidOperationException("DefaultPointSize must be finite and positive.");
        if (MaximumInstances <= 0)
            throw new InvalidOperationException("MaximumInstances must be positive.");
    }

    private int GetVisibleInstanceCount() =>
        Mathf.Clamp(
            Mathf.RoundToInt(_points.Length * _fluidDensity),
            Mathf.Min(_minimumFluidInstances, _points.Length),
            Mathf.Min(_maximumFluidInstances, _points.Length));

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static void ValidateFluidState(
        float density,
        float jitterIntensity,
        int minimumInstances,
        int maximumInstances)
    {
        if (!float.IsFinite(density) || density is < 0.0f or > 1.0f ||
            !float.IsFinite(jitterIntensity) || jitterIntensity is < 0.0f or > 1.0f ||
            minimumInstances < 0 || maximumInstances < minimumInstances)
        {
            throw new ArgumentOutOfRangeException(nameof(density), "Fluid swarm renderer state is invalid.");
        }
    }
}
