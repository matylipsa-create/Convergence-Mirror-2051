using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;
using Sinerys.Vision.Modes.Horde;

namespace ConquerOfDarkness;

public partial class PerformanceTest : Node
{
    private const int EnemyBatchSize = 25;
    private const int WarmupFramesPerStage = 120;
    private const double MeasurementSecondsPerStage = 5.0;
    private const double TargetFrameBudgetMilliseconds = 1000.0 / 120.0;
    private static readonly int[] EnemyStages =
    {
        HordeModeController.WaveDesignPeakEnemyCount,
        HordeModeController.MaximumWaveEnemyQuota
    };

    [Export]
    public PackedScene? EnemyScene { get; set; }

    private readonly List<double> _frameTimesMilliseconds = new();
    private readonly List<double> _engineProcessTimesMilliseconds = new();
    private bool _benchmarkPassed = true;

    public override async void _Ready()
    {
        if (EnemyScene is null)
            throw new InvalidOperationException("Performance test requires an enemy scene.");

        AddFloor();
        AddTestPlayer();
        GD.Print(
            $"PERF_TEST_SETUP stages={string.Join(",", EnemyStages)} " +
            $"warmup_frames_per_stage={WarmupFramesPerStage} " +
            $"measurement_seconds_per_stage={MeasurementSecondsPerStage:F1}");

        try
        {
            await RunStressTest();
        }
        catch (Exception exception)
        {
            GD.PushError($"Performance stress test failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task RunStressTest()
    {
        long allocatedBytesAtMeasurementStart = 0;
        long managedHeapAtMeasurementStart = 0;
        int spawnedEnemyCount = 0;

        for (int stageIndex = 0; stageIndex < EnemyStages.Length; stageIndex++)
        {
            int stageEnemyCount = EnemyStages[stageIndex];
            int enemiesToSpawn = stageEnemyCount - spawnedEnemyCount;
            while (enemiesToSpawn > 0)
            {
                int spawnBatch = (int)Math.Min(EnemyBatchSize, enemiesToSpawn);
                SpawnEnemies(spawnBatch, spawnedEnemyCount);
                spawnedEnemyCount += spawnBatch;
                enemiesToSpawn -= spawnBatch;
            }

            for (int frame = 0; frame < WarmupFramesPerStage; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            if (stageIndex == 0)
            {
                allocatedBytesAtMeasurementStart = GC.GetTotalAllocatedBytes(precise: false);
                managedHeapAtMeasurementStart = GC.GetTotalMemory(forceFullCollection: false);
            }

            await MeasureAndReportStage(
                EnemyStages[stageIndex],
                allocatedBytesAtMeasurementStart,
                managedHeapAtMeasurementStart);
        }

        GetTree().Quit(_benchmarkPassed ? 0 : 1);
    }

    private async Task MeasureAndReportStage(
        int enemyCount,
        long allocatedBytesAtMeasurementStart,
        long managedHeapAtMeasurementStart)
    {
        _frameTimesMilliseconds.Clear();
        _engineProcessTimesMilliseconds.Clear();
        var stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed.TotalSeconds < MeasurementSecondsPerStage)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            _frameTimesMilliseconds.Add(GetProcessDeltaTime() * 1000.0);
            _engineProcessTimesMilliseconds.Add(
                Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0);
        }
        stopwatch.Stop();

        if (_frameTimesMilliseconds.Count == 0)
            throw new InvalidOperationException($"No frame samples were captured for {enemyCount} enemies.");

        _frameTimesMilliseconds.Sort();
        _engineProcessTimesMilliseconds.Sort();
        int percentileIndex = (int)Math.Ceiling(_frameTimesMilliseconds.Count * 0.95) - 1;
        double p95ElapsedMilliseconds = _frameTimesMilliseconds[percentileIndex];
        double p95EngineProcessMilliseconds = _engineProcessTimesMilliseconds[percentileIndex];
        long allocatedBytes = Math.Max(
            0,
            GC.GetTotalAllocatedBytes(precise: false) - allocatedBytesAtMeasurementStart);
        long managedHeapBytes = GC.GetTotalMemory(forceFullCollection: false);
        long managedHeapDeltaBytes = managedHeapBytes - managedHeapAtMeasurementStart;
        bool isHeadless = DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase);
        bool engineProcessBudgetMet = p95EngineProcessMilliseconds < TargetFrameBudgetMilliseconds;
        bool observedFrameBudgetMet = p95ElapsedMilliseconds < TargetFrameBudgetMilliseconds;
        _benchmarkPassed &= engineProcessBudgetMet && (isHeadless || observedFrameBudgetMet);
        string observedFrameBudgetStatus = isHeadless
            ? "not_measured_headless"
            : observedFrameBudgetMet.ToString();
        double averageFps = _frameTimesMilliseconds.Count / stopwatch.Elapsed.TotalSeconds;
        double averageEngineProcessMilliseconds = 0.0;
        foreach (double sample in _engineProcessTimesMilliseconds)
            averageEngineProcessMilliseconds += sample;
        averageEngineProcessMilliseconds /= _engineProcessTimesMilliseconds.Count;

        GD.Print(
            $"PERF_TEST_RESULT enemies={enemyCount} samples={_frameTimesMilliseconds.Count} " +
            $"measurement_seconds={stopwatch.Elapsed.TotalSeconds:F2} " +
            $"average_fps={averageFps:F1} " +
            $"p95_engine_process_ms={p95EngineProcessMilliseconds:F3} " +
            $"p95_elapsed_ms={p95ElapsedMilliseconds:F3} " +
            $"avg_engine_process_ms={averageEngineProcessMilliseconds:F3} " +
            $"managed_allocated_bytes={allocatedBytes} " +
            $"managed_heap_bytes={managedHeapBytes} " +
            $"managed_heap_delta_bytes={managedHeapDeltaBytes} " +
            $"process_working_set_bytes={System.Environment.WorkingSet} " +
            $"display_driver={DisplayServer.GetName()} " +
            $"frame_budget_ms={TargetFrameBudgetMilliseconds:F3} " +
            $"fps120TargetMet={(isHeadless ? "not_measured_headless" : (averageFps >= 120.0).ToString())} " +
            $"engine_process_budget_met={engineProcessBudgetMet} " +
            $"observed_frame_budget_met={observedFrameBudgetStatus}");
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

    private void SpawnEnemies(int count, int firstEnemyIndex)
    {
        for (int index = firstEnemyIndex; index < firstEnemyIndex + count; index++)
        {
            double angle = Math.Tau * index / EnemyStages[^1];
            float radius = 8.0f + (index % 5) * 1.5f;
            var enemy = (EnemyScene
                ?? throw new InvalidOperationException("Performance test enemy scene is unavailable."))
                .Instantiate<EnemyController>();
            enemy.Position = new Vector3(
                (float)Math.Cos(angle) * radius,
                0.0f,
                (float)Math.Sin(angle) * radius);
            AddChild(enemy);
        }
    }
}
