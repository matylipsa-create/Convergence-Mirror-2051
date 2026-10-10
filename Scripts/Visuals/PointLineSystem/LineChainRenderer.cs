using System;
using System.IO;
using Godot;

namespace Sinerys.Vision.Visuals.PointLineSystem;

[GlobalClass]
public partial class LineChainRenderer : MultiMeshInstance3D
{
    private const int DefaultMaximumInstances = 10_000;
    private MultiMesh? _lineInstances;
    private ShaderMaterial? _lineMaterial;
    private Vector3[] _points = Array.Empty<Vector3>();
    private LineInstanceData[] _lines = Array.Empty<LineInstanceData>();
    private int _styleMode;
    private float _fluidDensity = 1.0f;
    private int _minimumFluidInstances;
    private int _maximumFluidInstances = int.MaxValue;

    [Export(PropertyHint.Range, "0.001,10.0,0.001")]
    public float DefaultLineThickness { get; set; } = 0.05f;

    [Export]
    public Shader? LineShader { get; set; }

    [Export(PropertyHint.Range, "1,100000,1")]
    public int MaximumInstances { get; set; } = DefaultMaximumInstances;

    public int LineCount => _lines.Length;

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
            PointLineData data = PointLineData.Load(jsonPath, 0.1f, DefaultLineThickness);
            SetGeometry(data.Points, data.Lines);
        }
        catch (Exception exception) when (exception is ArgumentException or
            InvalidDataException or IOException or System.Text.Json.JsonException)
        {
            GD.PushError($"LineChainRenderer could not load '{jsonPath}': {exception.Message}");
            throw;
        }
    }

    public void SetGeometry(
        System.Collections.Generic.IReadOnlyList<PointInstanceData> points,
        System.Collections.Generic.IReadOnlyList<LineInstanceData> lines)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count > MaximumInstances)
            throw new ArgumentOutOfRangeException(nameof(lines), $"Line count exceeds {MaximumInstances}.");

        var pointArray = new Vector3[points.Count];
        for (int index = 0; index < points.Count; index++)
        {
            Vector3 position = points[index].Position;
            if (!IsFinite(position))
                throw new ArgumentException($"Point {index} has a non-finite position.", nameof(points));
            pointArray[index] = position;
        }

        var lineArray = new LineInstanceData[lines.Count];
        for (int index = 0; index < lines.Count; index++)
        {
            LineInstanceData line = lines[index];
            if (line.FromIndex < 0 || line.FromIndex >= pointArray.Length ||
                line.ToIndex < 0 || line.ToIndex >= pointArray.Length ||
                line.FromIndex == line.ToIndex ||
                !float.IsFinite(line.Thickness) || line.Thickness <= 0.0f)
            {
                throw new ArgumentException($"Line {index} has invalid endpoints or thickness.", nameof(lines));
            }

            lineArray[index] = line;
        }

        _points = pointArray;
        _lines = lineArray;
        if (_lineInstances is not null)
            ApplyLines();
    }

    public void SetStyleMode(int styleMode)
    {
        if (styleMode is < 0 or > 2)
            throw new ArgumentOutOfRangeException(nameof(styleMode));

        _styleMode = styleMode;
        _lineMaterial?.SetShaderParameter("style_mode", styleMode);
    }

    public void SetVisualInstabilityFactor(float factor)
    {
        if (!float.IsFinite(factor) || factor is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(factor));

        _lineMaterial?.SetShaderParameter("breach_instability", factor);
    }

    public void SetGravitationalLens(Vector3 center, float radius, float strength)
    {
        if (!float.IsFinite(radius) || radius <= 0.0f ||
            !float.IsFinite(strength) || strength is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(radius));
        _lineMaterial?.SetShaderParameter("gravitational_lens_center", center);
        _lineMaterial?.SetShaderParameter("gravitational_lens_radius", radius);
        _lineMaterial?.SetShaderParameter("gravitational_lens_strength", strength);
    }

    public void SetFluidSwarmState(float density, float jitterIntensity, int minimumInstances, int maximumInstances)
    {
        if (!float.IsFinite(density) || density is < 0.0f or > 1.0f ||
            !float.IsFinite(jitterIntensity) || jitterIntensity is < 0.0f or > 1.0f ||
            minimumInstances < 0 || maximumInstances < minimumInstances)
        {
            throw new ArgumentOutOfRangeException(nameof(density), "Fluid swarm renderer state is invalid.");
        }

        _fluidDensity = density;
        _minimumFluidInstances = minimumInstances;
        _maximumFluidInstances = maximumInstances;
        if (_lineInstances is not null)
            _lineInstances.VisibleInstanceCount = GetVisibleInstanceCount();
        _lineMaterial?.SetShaderParameter("swarm_density", density);
        _lineMaterial?.SetShaderParameter("wireframe_jitter_intensity", jitterIntensity);
    }

    public void SetAberrationRendering(float instability, Color emissionColor)
        => SetVisualParameters(instability, emissionColor);

    public void SetVisualParameters(float instability, Color emissionColor)
    {
        SetVisualInstabilityFactor(instability);
        _lineMaterial?.SetShaderParameter("base_color", emissionColor);
        _lineMaterial?.SetShaderParameter("emission_strength", 1.0f);
    }

    public long GetEstimatedInstanceBufferBytes() => (long)LineCount * 64;

    private void SetupMultiMesh()
    {
        _lineMaterial = CreateMaterial();
        _lineInstances = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = PointLineMeshLibrary.GetUnitQuad(),
            InstanceCount = 0
        };
        Multimesh = _lineInstances;
        MaterialOverride = _lineMaterial;
        ApplyLines();
    }

    private ShaderMaterial CreateMaterial()
    {
        Shader shader = LineShader ?? PointLineShaderLibrary.LoadUnifiedShader();

        var material = new ShaderMaterial
        {
            Shader = shader,
            ResourceLocalToScene = true
        };
        material.SetShaderParameter("billboard_enabled", false);
        material.SetShaderParameter("line_mode", true);
        material.SetShaderParameter("style_mode", _styleMode);
        material.SetShaderParameter("swarm_density", _fluidDensity);
        return material;
    }

    private void ApplyLines()
    {
        if (_lineInstances is null)
            return;

        _lineInstances.InstanceCount = _lines.Length;
        _lineInstances.VisibleInstanceCount = GetVisibleInstanceCount();
        for (int index = 0; index < _lines.Length; index++)
        {
            LineInstanceData line = _lines[index];
            Vector3 from = _points[line.FromIndex];
            Vector3 to = _points[line.ToIndex];
            Vector3 direction = to - from;
            float length = direction.Length();
            if (length <= 0.0001f)
            {
                _lineInstances.SetInstanceTransform(index, Transform3D.Identity);
                _lineInstances.SetInstanceColor(index, Colors.Transparent);
                continue;
            }

            direction /= length;
            Vector3 up = Mathf.Abs(direction.Dot(Vector3.Up)) > 0.99f
                ? Vector3.Right
                : Vector3.Up;
            Vector3 right = direction.Cross(up).Normalized();
            Vector3 normal = right.Cross(direction).Normalized();
            var basis = new Basis(
                right * line.Thickness,
                direction * length,
                normal);
            _lineInstances.SetInstanceTransform(index, new Transform3D(basis, (from + to) * 0.5f));
            _lineInstances.SetInstanceColor(index, line.Color);
        }
    }

    private void ValidateSettings()
    {
        if (!float.IsFinite(DefaultLineThickness) || DefaultLineThickness <= 0.0f)
            throw new InvalidOperationException("DefaultLineThickness must be finite and positive.");
        if (MaximumInstances <= 0)
            throw new InvalidOperationException("MaximumInstances must be positive.");
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private int GetVisibleInstanceCount() =>
        Mathf.Clamp(
            Mathf.RoundToInt(_lines.Length * _fluidDensity),
            Mathf.Min(_minimumFluidInstances, _lines.Length),
            Mathf.Min(_maximumFluidInstances, _lines.Length));
}
