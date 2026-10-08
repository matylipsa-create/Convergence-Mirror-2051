using System;
using System.Collections.Generic;
using System.Diagnostics;
using Godot;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace ConquerOfDarkness;

public partial class PointLineRendererTestRunner : Node
{
    private const int BuildingCount = 10;
    private const int PointsPerBuilding = 200;
    private const int LinesPerBuilding = 100;
    private const int FramesToSample = 180;
    private readonly List<(PointCloudRenderer Points, LineChainRenderer Lines)> _renderers = new();
    private int _failures;

    public override async void _Ready()
    {
        var camera = new Camera3D
        {
            Name = "BenchmarkCamera",
            Position = new Vector3(0.0f, 0.0f, 28.0f),
            Current = true
        };
        AddChild(camera);
        camera.LookAt(Vector3.Zero);

        try
        {
            ValidateSampleStructures();
            ValidateVoxelExport();
        }
        catch (Exception exception)
        {
            GD.PushError($"Point-line preflight failed: {exception}");
            GetTree().Quit(1);
            return;
        }
        double bufferBytesBefore = Performance.GetMonitor(Performance.Monitor.RenderBufferMemUsed);
        BuildBenchmarkBuildings();
        for (int frame = 0; frame < 4; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        var stopwatch = Stopwatch.StartNew();
        for (int frame = 0; frame < FramesToSample; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        stopwatch.Stop();

        double measuredFps = stopwatch.Elapsed.TotalSeconds > 0.0
            ? FramesToSample / stopwatch.Elapsed.TotalSeconds
            : 0.0;
        double drawCalls = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        double bufferBytesAfter = Performance.GetMonitor(Performance.Monitor.RenderBufferMemUsed);
        long geometryBytes = PointLineMeshLibrary.EstimatedGeometryBytes;
        long instanceBytes = (long)BuildingCount *
            (PointsPerBuilding + LinesPerBuilding) * 64;
        double bufferDeltaBytes = Math.Max(0.0, bufferBytesAfter - bufferBytesBefore);
        long totalPoints = 0;
        long totalLines = 0;
        foreach ((PointCloudRenderer points, LineChainRenderer lines) in _renderers)
        {
            totalPoints += points.PointCount;
            totalLines += lines.LineCount;
        }

        Assert(totalPoints == 2_000, $"Expected 2,000 points, got {totalPoints}.");
        Assert(totalLines == 1_000, $"Expected 1,000 lines, got {totalLines}.");
        Assert(_renderers.Count == BuildingCount,
            "Expected one point MultiMesh and one line MultiMesh per building.");

        GD.Print(
            $"POINT_LINE_BENCHMARK fps={measuredFps:F1}; " +
            $"drawCallsLastFrame={drawCalls:F0}; sharedGeometryEstimateBytes={geometryBytes}; " +
            $"instanceBufferEstimateBytes={instanceBytes}; " +
            $"globalBufferMemoryDeltaBytes={bufferDeltaBytes:F0}; " +
            $"fps120TargetMet={measuredFps >= 120.0}; " +
            $"drawCallTargetMet={drawCalls > 0.0 && drawCalls <= 20.0}; " +
            $"instanceBufferUnder100KB={instanceBytes < 100_000}; " +
            "note=FPS and rendering memory in headless mode are not Intel GPU measurements.");
        GD.Print(
            $"Point-line renderer tests: {(_failures == 0 ? "PASS" : "FAIL")}; " +
            $"assertions={_assertions}.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private int _assertions;

    private void ValidateSampleStructures()
    {
        foreach ((string id, _) in new[]
        {
            ("pointline_demo_cabin", -5.0f),
            ("pointline_demo_shelter", 0.0f),
            ("pointline_demo_tower", 5.0f)
        })
        {
            var builder = new StructureBuilder();
            Node3D structure = builder.Build(id);
            Assert(structure.GetChildCount() == 2, $"{id} did not build point and line renderers.");
            Assert(structure.GetNodeOrNull<PointCloudRenderer>("Points") is not null,
                $"{id} is missing its point renderer.");
            Assert(structure.GetNodeOrNull<LineChainRenderer>("Lines") is not null,
                $"{id} is missing its line renderer.");
            structure.Free();
            builder.Free();
        }
    }

    private void ValidateVoxelExport()
    {
        string outputPath = $"user://pointline_export_test_{Guid.NewGuid():N}.json";
        var converter = new VoxelPointBuilder();
        try
        {
            converter.BuildFromVoxels(
                new[]
                {
                    new VoxelPointBuilder.Voxel(Vector3I.Zero, Colors.White),
                    new VoxelPointBuilder.Voxel(Vector3I.Right, Colors.White)
                },
                outputPath);

            PointLineData data = PointLineData.Load(outputPath, 0.1f, 0.05f);
            Assert(data.Points.Count == 2, "Voxel export did not retain both surface voxels.");
            Assert(data.Lines.Count == 1, "Voxel export did not emit the shared edge.");
        }
        finally
        {
            string absolutePath = ProjectSettings.GlobalizePath(outputPath);
            if (System.IO.File.Exists(absolutePath))
                System.IO.File.Delete(absolutePath);
            converter.Free();
        }
    }

    private void BuildBenchmarkBuildings()
    {
        for (int buildingIndex = 0; buildingIndex < BuildingCount; buildingIndex++)
        {
            var points = new PointInstanceData[PointsPerBuilding];
            var lines = new LineInstanceData[LinesPerBuilding];
            for (int index = 0; index < PointsPerBuilding; index++)
            {
                float x = (index % 20 - 9.5f) * 0.055f;
                float y = (index / 20 - 4.5f) * 0.055f;
                var color = new Color(
                    0.25f + (buildingIndex % 3) * 0.2f,
                    0.55f,
                    0.72f - (buildingIndex % 2) * 0.15f,
                    1.0f);
                points[index] = new PointInstanceData(new Vector3(x, y, 0.0f), color, 0.06f);
            }

            for (int index = 0; index < LinesPerBuilding; index++)
            {
                lines[index] = new LineInstanceData(index * 2, index * 2 + 1, Colors.DarkSlateGray, 0.025f);
            }

            var building = new Node3D
            {
                Name = $"BenchmarkBuilding{buildingIndex}",
                Position = new Vector3((buildingIndex - 4.5f) * 1.8f, 0.0f, 0.0f)
            };
            var pointRenderer = new PointCloudRenderer { Name = "Points" };
            pointRenderer.SetPoints(points);
            var lineRenderer = new LineChainRenderer { Name = "Lines" };
            lineRenderer.SetGeometry(points, lines);
            building.AddChild(pointRenderer);
            building.AddChild(lineRenderer);
            AddChild(building);
            _renderers.Add((pointRenderer, lineRenderer));
        }
    }

    private void Assert(bool condition, string message)
    {
        _assertions++;
        if (condition)
            return;

        _failures++;
        GD.PushError(message);
    }
}
