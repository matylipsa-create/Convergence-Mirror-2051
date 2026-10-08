using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Sinerys.Vision.Visuals.PointLineSystem;

[GlobalClass]
public partial class VoxelPointBuilder : Node
{
    private static readonly Vector3I[] SurfaceNeighbors =
    {
        new(1, 0, 0),
        new(-1, 0, 0),
        new(0, 1, 0),
        new(0, -1, 0),
        new(0, 0, 1),
        new(0, 0, -1)
    };

    private static readonly Vector3I[] PositiveEdgeNeighbors =
    {
        new(1, 0, 0),
        new(0, 1, 0),
        new(0, 0, 1)
    };

    public struct Voxel
    {
        public Vector3I Position { get; set; }
        public Color Color { get; set; }

        public Voxel(Vector3I position, Color color)
        {
            Position = position;
            Color = color;
        }
    }

    public void BuildFromVoxels(IReadOnlyList<Voxel> voxels, string outputPath)
    {
        ArgumentNullException.ThrowIfNull(voxels);
        if (string.IsNullOrWhiteSpace(outputPath))
            throw new ArgumentException("Voxel output path cannot be empty.", nameof(outputPath));

        var voxelColors = new Dictionary<Vector3I, Color>(voxels.Count);
        foreach (Voxel voxel in voxels)
        {
            if (!voxelColors.TryAdd(voxel.Position, voxel.Color))
                throw new InvalidDataException($"Voxel position {voxel.Position} occurs more than once.");
        }

        var points = new List<PointDocument>();
        var indexMap = new Dictionary<Vector3I, int>();
        foreach (Voxel voxel in voxels)
        {
            if (!IsSurfaceVoxel(voxel.Position, voxelColors))
                continue;

            indexMap.Add(voxel.Position, points.Count);
            points.Add(new PointDocument
            {
                Pos = new[] { (float)voxel.Position.X, (float)voxel.Position.Y, (float)voxel.Position.Z },
                Color = ToHtmlColor(voxel.Color),
                Size = 0.1f
            });
        }

        var lines = new List<LineDocument>();
        foreach (Voxel voxel in voxels)
        {
            if (!indexMap.TryGetValue(voxel.Position, out int fromIndex))
                continue;

            foreach (Vector3I direction in PositiveEdgeNeighbors)
            {
                if (!indexMap.TryGetValue(voxel.Position + direction, out int toIndex))
                    continue;

                lines.Add(new LineDocument
                {
                    From = fromIndex,
                    To = toIndex,
                    Color = "#222222",
                    Thickness = 0.05f
                });
            }
        }

        var output = new OutputDocument { Points = points, Lines = lines };
        string json = JsonSerializer.Serialize(output, new JsonSerializerOptions { WriteIndented = true });
        WriteOutput(outputPath, json);
    }

    private static bool IsSurfaceVoxel(Vector3I position, Dictionary<Vector3I, Color> voxels)
    {
        foreach (Vector3I neighbor in SurfaceNeighbors)
        {
            if (!voxels.ContainsKey(position + neighbor))
                return true;
        }

        return false;
    }

    private static string ToHtmlColor(Color color)
    {
        string value = color.ToHtml();
        return value.StartsWith('#') ? value : $"#{value}";
    }

    private static void WriteOutput(string outputPath, string json)
    {
        string resolvedPath = outputPath.StartsWith("res://", StringComparison.Ordinal) ||
            outputPath.StartsWith("user://", StringComparison.Ordinal)
                ? ProjectSettings.GlobalizePath(outputPath)
                : outputPath;

        string? directory = Path.GetDirectoryName(resolvedPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        using var file = Godot.FileAccess.Open(resolvedPath, Godot.FileAccess.ModeFlags.Write);
        if (file is null)
        {
            Error error = Godot.FileAccess.GetOpenError();
            throw new IOException($"Could not open voxel output '{outputPath}' (Godot error: {error}).");
        }

        file.StoreString(json);
        Error storeError = file.GetError();
        if (storeError != Error.Ok)
            throw new IOException($"Could not write voxel output '{outputPath}' (Godot error: {storeError}).");
    }

    private sealed class OutputDocument
    {
        [JsonPropertyName("points")]
        public List<PointDocument> Points { get; set; } = new();

        [JsonPropertyName("lines")]
        public List<LineDocument> Lines { get; set; } = new();
    }

    private sealed class PointDocument
    {
        [JsonPropertyName("pos")]
        public float[] Pos { get; set; } = Array.Empty<float>();

        [JsonPropertyName("color")]
        public string Color { get; set; } = "#ffffff";

        [JsonPropertyName("size")]
        public float Size { get; set; }
    }

    private sealed class LineDocument
    {
        [JsonPropertyName("from")]
        public int From { get; set; }

        [JsonPropertyName("to")]
        public int To { get; set; }

        [JsonPropertyName("color")]
        public string Color { get; set; } = "#222222";

        [JsonPropertyName("thickness")]
        public float Thickness { get; set; }
    }
}
