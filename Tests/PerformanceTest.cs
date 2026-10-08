using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace ConquerOfDarkness;

public partial class PerformanceTest : Node
{
    private const int EnemyCount = 100;
    private const int WarmupFrames = 300;
    private const int MeasurementFrames = 600;
    private const double TargetFrameBudgetMilliseconds = 1000.0 / 120.0;

    [Export]
    public PackedScene? EnemyScene { get; set; }

    private readonly List<double> _frameTimesMilliseconds = new(MeasurementFrames);
    private readonly List<double> _engineProcessTimesMilliseconds = new(MeasurementFrames);
    private int _frame;
    private long _allocatedBytesAtMeasurementStart;
    private long _managedHeapAtMeasurementStart;
    private bool _isFinishing;

    public override void _Ready()
    {
        if (EnemyScene is null)
            throw new InvalidOperationException("Performance test requires an enemy scene.");

        AddFloor();
        AddTestPlayer();
        SpawnEnemies();
        GD.Print($"PERF_TEST_SETUP enemies={EnemyCount} warmup_frames={WarmupFrames} samples={MeasurementFrames}");
    }

    public override void _Process(double delta)
    {
        if (_isFinishing)
            return;

        _frame++;
        if (_frame <= WarmupFrames)
        {
            if (_frame == WarmupFrames)
            {
                _allocatedBytesAtMeasurementStart = GC.GetTotalAllocatedBytes(precise: false);
                _managedHeapAtMeasurementStart = GC.GetTotalMemory(forceFullCollection: false);
            }
            return;
        }

        _frameTimesMilliseconds.Add(delta * 1000.0);
        _engineProcessTimesMilliseconds.Add(
            Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0);
        if (_frameTimesMilliseconds.Count < MeasurementFrames)
            return;

        _frameTimesMilliseconds.Sort();
        _engineProcessTimesMilliseconds.Sort();
        int percentileIndex = (int)Math.Ceiling(_frameTimesMilliseconds.Count * 0.95) - 1;
        double p95ElapsedMilliseconds = _frameTimesMilliseconds[percentileIndex];
        double p95EngineProcessMilliseconds = _engineProcessTimesMilliseconds[percentileIndex];
        long allocatedBytes = Math.Max(
            0,
            GC.GetTotalAllocatedBytes(precise: false) - _allocatedBytesAtMeasurementStart);
        long managedHeapBytes = GC.GetTotalMemory(forceFullCollection: false);
        long managedHeapDeltaBytes = managedHeapBytes - _managedHeapAtMeasurementStart;
        bool isHeadless = DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase);
        bool engineProcessBudgetMet = p95EngineProcessMilliseconds < TargetFrameBudgetMilliseconds;
        bool observedFrameBudgetMet = p95ElapsedMilliseconds < TargetFrameBudgetMilliseconds;
        bool benchmarkPassed = engineProcessBudgetMet && (isHeadless || observedFrameBudgetMet);
        string observedFrameBudgetStatus = isHeadless
            ? "not_measured_headless"
            : observedFrameBudgetMet.ToString();
        double averageEngineProcessMilliseconds = 0.0;
        foreach (double sample in _engineProcessTimesMilliseconds)
            averageEngineProcessMilliseconds += sample;
        averageEngineProcessMilliseconds /= _engineProcessTimesMilliseconds.Count;

        GD.Print(
            $"PERF_TEST_RESULT enemies={EnemyCount} frames={MeasurementFrames} " +
            $"p95_engine_process_ms={p95EngineProcessMilliseconds:F3} " +
            $"p95_elapsed_ms={p95ElapsedMilliseconds:F3} " +
            $"avg_engine_process_ms={averageEngineProcessMilliseconds:F3} " +
            $"managed_allocated_bytes={allocatedBytes} " +
            $"managed_heap_bytes={managedHeapBytes} " +
            $"managed_heap_delta_bytes={managedHeapDeltaBytes} " +
            $"process_working_set_bytes={System.Environment.WorkingSet} " +
            $"display_driver={DisplayServer.GetName()} " +
            $"frame_budget_ms={TargetFrameBudgetMilliseconds:F3} " +
            $"engine_process_budget_met={engineProcessBudgetMet} " +
            $"observed_frame_budget_met={observedFrameBudgetStatus}");

        _ = FinishBenchmarkAsync(benchmarkPassed ? 0 : 1);
    }

    private async Task FinishBenchmarkAsync(int exitCode)
    {
        _isFinishing = true;
        foreach (Node child in GetChildren())
            child.QueueFree();

        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GetTree().Quit(exitCode);
    }

    private void AddTestPlayer()
    {
        var player = new CharacterBody3D { Name = "PerformanceTestPlayer" };
        player.AddToGroup("Player");
        var collision = new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.4f, Height = 1.8f },
            Position = new Vector3(0.0f, 0.9f, 0.0f)
        };
        player.AddChild(collision);
        AddChild(player);
    }

    private void AddFloor()
    {
        var floor = new StaticBody3D { Name = "PerformanceTestFloor" };
        var collision = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(200.0f, 1.0f, 200.0f) },
            Position = new Vector3(0.0f, -0.5f, 0.0f)
        };
        floor.AddChild(collision);
        AddChild(floor);
    }

    private void SpawnEnemies()
    {
        for (int index = 0; index < EnemyCount; index++)
        {
            double angle = Math.Tau * index / EnemyCount;
            float radius = 8.0f + (index % 5) * 1.5f;
            var enemy = EnemyScene!.Instantiate<EnemyController>();
            enemy.Position = new Vector3(
                (float)Math.Cos(angle) * radius,
                0.0f,
                (float)Math.Sin(angle) * radius);
            AddChild(enemy);
        }
    }
}
