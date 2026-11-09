using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;

namespace Convergence.Visuals;

[GlobalClass]
public partial class JsonToonRenderer : Node3D
{
    [Export]
    public string JsonPath { get; set; } = "res://Data/Art/CharacterBlueprint.json";

    [Export(PropertyHint.Range, "8,128,1")]
    public int CurveResolution { get; set; } = 48;

    [Export(PropertyHint.Range, "0.001,0.5,0.001")]
    public float LineThickness { get; set; } = 0.035f;

    [Export]
    public Color InkColor { get; set; } = new(0.05f, 0.05f, 0.08f);

    [Export]
    public int NoiseSeed { get; set; } = 2051;

    private ImmediateMesh? _mesh;
    private FastNoiseLite? _noise;

    public override void _Ready()
    {
        if (string.IsNullOrWhiteSpace(JsonPath) ||
            CurveResolution is < 8 or > 128 ||
            !float.IsFinite(LineThickness) || LineThickness <= 0.0f)
        {
            throw new InvalidOperationException("JsonToonRenderer configuration is invalid.");
        }

        _noise = new FastNoiseLite
        {
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.1f,
            Seed = NoiseSeed
        };
        GenerateFromJson(ReadJson(JsonPath));
    }

    private void GenerateFromJson(string json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("Proportions", out JsonElement proportions) ||
            proportions.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Character blueprint requires a Proportions object.");
        }

        float head = ReadPositiveProperty(proportions, "HeadSize");
        float torsoHeight = ReadPositiveProperty(proportions, "TorsoHeight");
        float torsoWidth = ReadPositiveProperty(proportions, "TorsoWidth");
        float legLength = ReadPositiveProperty(proportions, "LegLength");
        float inkDensity = root.TryGetProperty("InkDensity", out JsonElement densityElement)
            ? ReadPositiveValue(densityElement, "InkDensity", allowZero: true)
            : 0.08f;

        _mesh = new ImmediateMesh();
        var renderer = new MeshInstance3D
        {
            Name = "OrganicInkContours",
            Mesh = _mesh,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = InkColor,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled
            }
        };
        AddChild(renderer);
        _mesh.SurfaceBegin(Mesh.PrimitiveType.Triangles);
        DrawOrganicShape(new Vector3(0.0f, legLength + torsoHeight * 0.5f, 0.0f),
            torsoWidth, torsoHeight, inkDensity);
        DrawOrganicShape(new Vector3(0.0f, legLength + torsoHeight + head, 0.0f),
            head * 1.65f, head * 1.8f, inkDensity);
        DrawOrganicShape(new Vector3(-torsoWidth * 0.67f, legLength + torsoHeight * 0.76f, 0.0f),
            torsoWidth * 0.78f, torsoHeight * 0.2f, inkDensity);
        DrawOrganicShape(new Vector3(torsoWidth * 0.67f, legLength + torsoHeight * 0.76f, 0.0f),
            torsoWidth * 0.78f, torsoHeight * 0.2f, inkDensity);
        DrawOrganicShape(new Vector3(-torsoWidth * 0.24f, legLength * 0.5f, 0.0f),
            torsoWidth * 0.32f, legLength, inkDensity * 0.65f);
        DrawOrganicShape(new Vector3(torsoWidth * 0.24f, legLength * 0.5f, 0.0f),
            torsoWidth * 0.32f, legLength, inkDensity * 0.65f);
        _mesh.SurfaceEnd();
        GD.Print("[JsonToonRenderer] Organic contour curves generated with seeded ink noise.");
    }

    private void DrawOrganicShape(Vector3 center, float width, float height, float noiseAmount)
    {
        var curve = new Curve3D { Closed = true, BakeInterval = 0.08f };
        int controlCount = Math.Max(8, CurveResolution / 6);
        for (int index = 0; index < controlCount; index++)
        {
            float angle = Mathf.Tau * index / controlCount;
            Vector3 tangent = new(-Mathf.Sin(angle), Mathf.Cos(angle), 0.0f);
            Vector3 point = center + new Vector3(
                Mathf.Cos(angle) * width * 0.5f,
                Mathf.Sin(angle) * height * 0.5f,
                0.0f);
            float handleLength = Mathf.Min(width, height) * 0.18f;
            curve.AddPoint(point, -tangent * handleLength, tangent * handleLength);
        }

        Vector3[] samples = curve.GetBakedPoints();
        if (samples.Length < 2)
            throw new InvalidOperationException("JsonToonRenderer could not bake a contour curve.");

        Vector3[] noisyPoints = samples
            .Select(sample => ApplyInkNoise(sample, noiseAmount))
            .ToArray();
        for (int index = 0; index < noisyPoints.Length; index++)
        {
            Vector3 start = noisyPoints[index];
            Vector3 end = noisyPoints[(index + 1) % noisyPoints.Length];
            Vector3 direction = end - start;
            if (direction.LengthSquared() <= Mathf.Epsilon)
                continue;

            Vector3 offset = new Vector3(-direction.Y, direction.X, 0.0f).Normalized() *
                (LineThickness * 0.5f);
            Vector3 leftStart = start + offset;
            Vector3 rightStart = start - offset;
            Vector3 leftEnd = end + offset;
            Vector3 rightEnd = end - offset;
            _mesh!.SurfaceAddVertex(leftStart);
            _mesh.SurfaceAddVertex(rightStart);
            _mesh.SurfaceAddVertex(leftEnd);
            _mesh.SurfaceAddVertex(leftEnd);
            _mesh.SurfaceAddVertex(rightStart);
            _mesh.SurfaceAddVertex(rightEnd);
        }
    }

    private Vector3 ApplyInkNoise(Vector3 point, float amount)
    {
        float xNoise = _noise!.GetNoise2D(point.X + 11.0f, point.Y + 3.0f);
        float yNoise = _noise.GetNoise2D(point.X - 7.0f, point.Y + 19.0f);
        return point + new Vector3(xNoise, yNoise, 0.0f) * amount;
    }

    private static string ReadJson(string path)
    {
        if (path.StartsWith("res://", StringComparison.Ordinal) ||
            path.StartsWith("user://", StringComparison.Ordinal))
        {
            if (!Godot.FileAccess.FileExists(path))
                throw new FileNotFoundException($"Character blueprint was not found: '{path}'.");
            using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read)
                ?? throw new IOException($"Could not open character blueprint '{path}'.");
            return file.GetAsText();
        }

        return File.ReadAllText(path);
    }

    private static float ReadPositiveProperty(JsonElement parent, string propertyName, bool allowZero = false)
    {
        if (!parent.TryGetProperty(propertyName, out JsonElement element))
            throw new InvalidDataException($"Character blueprint is missing '{propertyName}'.");
        return ReadPositiveValue(element, propertyName, allowZero);
    }

    private static float ReadPositiveValue(JsonElement element, string propertyName, bool allowZero)
    {
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetSingle(out float value) ||
            !float.IsFinite(value) || (allowZero ? value < 0.0f : value <= 0.0f))
        {
            throw new InvalidDataException($"Character blueprint '{propertyName}' must be a finite positive number.");
        }

        return value;
    }
}
