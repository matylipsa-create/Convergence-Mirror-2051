using System;
using System.IO;
using Godot;

namespace Sinerys.Vision.Visuals.PointLineSystem;

[GlobalClass]
public partial class StructureBuilder : Node3D
{
    [Export]
    public string StructureId { get; set; } = string.Empty;

    [Export]
    public Vector3 BuildPosition { get; set; }

    [Export]
    public float RotationY { get; set; }

    public Node3D Build(string structureId)
    {
        if (string.IsNullOrWhiteSpace(structureId) ||
            structureId.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ||
            structureId.Contains('/') || structureId.Contains('\\') ||
            structureId.Contains("..", StringComparison.Ordinal))
        {
            throw new ArgumentException("StructureId must be a simple file name.", nameof(structureId));
        }

        string jsonPath = $"res://Data/Points/{structureId}.json";
        if (!Godot.FileAccess.FileExists(jsonPath))
            throw new FileNotFoundException($"Structure data was not found: '{jsonPath}'.");

        PointLineData data = PointLineData.Load(jsonPath, 0.1f, 0.05f);
        var root = new Node3D
        {
            Name = structureId,
            Position = BuildPosition,
            Rotation = new Vector3(Rotation.X, Rotation.Y + RotationY, Rotation.Z)
        };

        var pointsRenderer = new PointCloudRenderer { Name = "Points" };
        pointsRenderer.SetPoints(data.Points);
        var linesRenderer = new LineChainRenderer { Name = "Lines" };
        linesRenderer.SetGeometry(data.Points, data.Lines);
        root.AddChild(pointsRenderer);
        root.AddChild(linesRenderer);
        return root;
    }

    public Node3D BuildConfigured()
    {
        if (string.IsNullOrWhiteSpace(StructureId))
            throw new InvalidOperationException("StructureId must be set before BuildConfigured is called.");

        return Build(StructureId);
    }

    public Node3D BuildAndAdd(string structureId)
    {
        Node3D structure = Build(structureId);
        AddChild(structure);
        return structure;
    }
}
