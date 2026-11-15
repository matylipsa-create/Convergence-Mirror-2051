using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;

namespace ConquerOfDarkness.Tests;

public partial class FpsTestRunner : Node3D
{
    private const int WarmupFramesPerStage = 120;
    private const double MeasurementSecondsPerStage = 5.0;
    private const double TargetFrameBudgetMilliseconds = 1000.0 / 120.0;
    private static readonly int[] BenchmarkEnemyCounts = { 50, 100, 200 };

    [Export]
    public PackedScene? EnemyScene { get; set; }

    [Export]
    public bool RunBenchmarkOnStart { get; set; } = true;

    [Export(PropertyHint.Range, "0,300,10")]
    public int InitialEnemyCount { get; set; } = 50;

    private readonly List<EnemyController> _enemies = new();
    private Label? _statusLabel;
    private float _elapsedSeconds;
    private int _frames;
    private int _minimumSimulationTickInterval;
    private int _maximumSimulationTickInterval;

    public override async void _Ready()
    {
        if (EnemyScene is null)
            throw new InvalidOperationException("FPS test runner requires an enemy scene.");
        if (InitialEnemyCount is < 0 or > 300)
            throw new ArgumentOutOfRangeException(nameof(InitialEnemyCount));

        BuildTestWorld();
        BuildInterface();
        if (RunBenchmarkOnStart)
        {
            await RunBenchmarkSequence();
        }
        else
        {
            SetEnemyCount(InitialEnemyCount);
        }
    }

    public override void _Process(double delta)
    {
        _elapsedSeconds += (float)delta;
        _frames++;
        if (_elapsedSeconds < 1.0f)
            return;

        int fps = Mathf.RoundToInt(_frames / _elapsedSeconds);
        string status = $"FPS: {fps}  |  Enemigos: {_enemies.Count}";
        GD.Print($"[FPS TEST] {status}");
        if (_statusLabel is not null)
            _statusLabel.Text = status;
        _elapsedSeconds = 0.0f;
        _frames = 0;
    }

    private async Task RunBenchmarkSequence()
    {
        bool isHeadless = DisplayServer.GetName().Equals("headless", StringComparison.OrdinalIgnoreCase);
        foreach (int enemyCount in BenchmarkEnemyCounts)
        {
            SetEnemyCount(enemyCount);
            for (int frame = 0; frame < WarmupFramesPerStage; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            var frameTimesMilliseconds = new List<double>();
            var engineProcessTimesMilliseconds = new List<double>();
            var physicsProcessTimesMilliseconds = new List<double>();
            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.Elapsed.TotalSeconds < MeasurementSecondsPerStage)
            {
                long frameStart = Stopwatch.GetTimestamp();
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                frameTimesMilliseconds.Add(
                    (Stopwatch.GetTimestamp() - frameStart) * 1000.0 / Stopwatch.Frequency);
                engineProcessTimesMilliseconds.Add(
                    Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0);
                physicsProcessTimesMilliseconds.Add(
                    Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000.0);
            }
            stopwatch.Stop();

            if (frameTimesMilliseconds.Count == 0)
            {
                GD.PushError($"FPS benchmark captured no frames for {enemyCount} enemies.");
                GetTree().Quit(1);
                return;
            }

            frameTimesMilliseconds.Sort();
            engineProcessTimesMilliseconds.Sort();
            physicsProcessTimesMilliseconds.Sort();
            int percentileIndex = (int)Math.Ceiling(frameTimesMilliseconds.Count * 0.95) - 1;
            double p95FrameMilliseconds = frameTimesMilliseconds[percentileIndex];
            double p95EngineProcessMilliseconds = engineProcessTimesMilliseconds[percentileIndex];
            double p95PhysicsProcessMilliseconds = physicsProcessTimesMilliseconds[percentileIndex];
            double averageEngineProcessMilliseconds = 0.0;
            foreach (double sample in engineProcessTimesMilliseconds)
                averageEngineProcessMilliseconds += sample;
            averageEngineProcessMilliseconds /= engineProcessTimesMilliseconds.Count;
            double averagePhysicsProcessMilliseconds = 0.0;
            foreach (double sample in physicsProcessTimesMilliseconds)
                averagePhysicsProcessMilliseconds += sample;
            averagePhysicsProcessMilliseconds /= physicsProcessTimesMilliseconds.Count;

            double averageFps = frameTimesMilliseconds.Count / stopwatch.Elapsed.TotalSeconds;
            bool engineProcessBudgetMet =
                p95EngineProcessMilliseconds < TargetFrameBudgetMilliseconds;
            bool observedFrameBudgetMet = p95FrameMilliseconds < TargetFrameBudgetMilliseconds;
            string observedFrameBudgetStatus = isHeadless
                ? "not_measured_headless"
                : observedFrameBudgetMet.ToString();
            string fps120TargetStatus = isHeadless
                ? "not_measured_headless"
                : (averageFps >= 120.0).ToString();

            GD.Print(
                $"FPS_TEST_RESULT enemies={enemyCount} samples={frameTimesMilliseconds.Count} " +
                $"measurement_seconds={stopwatch.Elapsed.TotalSeconds:F2} " +
                $"average_fps={averageFps:F1} " +
                $"p95_frame_ms={p95FrameMilliseconds:F3} " +
                $"p95_engine_process_ms={p95EngineProcessMilliseconds:F3} " +
                $"p95_physics_process_ms={p95PhysicsProcessMilliseconds:F3} " +
                $"avg_engine_process_ms={averageEngineProcessMilliseconds:F3} " +
                $"avg_physics_process_ms={averagePhysicsProcessMilliseconds:F3} " +
                $"simulation_tick_interval_range={_minimumSimulationTickInterval}-{_maximumSimulationTickInterval} " +
                $"display_driver={DisplayServer.GetName()} " +
                $"frame_budget_ms={TargetFrameBudgetMilliseconds:F3} " +
                $"fps120TargetMet={fps120TargetStatus} " +
                $"engine_process_budget_met={engineProcessBudgetMet} " +
                $"observed_frame_budget_met={observedFrameBudgetStatus}");
        }

        GD.Print("[FPS TEST] Benchmark completed for 50, 100, and 200 enemies.");
        if (isHeadless)
            GetTree().Quit();
    }

    private void BuildTestWorld()
    {
        var floor = new StaticBody3D { Name = "FpsTestFloor" };
        floor.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(200.0f, 1.0f, 200.0f) },
            Position = new Vector3(0.0f, -0.5f, 0.0f)
        });
        floor.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(200.0f, 200.0f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.08f, 0.1f, 0.14f),
                Roughness = 1.0f
            }
        });
        AddChild(floor);

        var player = new CharacterBody3D { Name = "FpsTestPlayer" };
        player.AddToGroup("Player");
        player.AddChild(new CollisionShape3D
        {
            Shape = new CapsuleShape3D { Radius = 0.4f, Height = 1.8f },
            Position = new Vector3(0.0f, 0.9f, 0.0f)
        });
        AddChild(player);

        var camera = new Camera3D
        {
            Name = "FpsTestCamera",
            Position = new Vector3(0.0f, 34.0f, 34.0f),
            Current = true
        };
        AddChild(camera);
        camera.LookAt(Vector3.Zero, Vector3.Up);
    }

    private void BuildInterface()
    {
        var layer = new CanvasLayer { Name = "FpsTestInterface" };
        AddChild(layer);

        var panel = new PanelContainer
        {
            Position = new Vector2(20.0f, 20.0f),
            CustomMinimumSize = new Vector2(370.0f, 0.0f)
        };
        layer.AddChild(panel);

        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 8);
        panel.AddChild(layout);

        _statusLabel = new Label { Text = "FPS: esperando medición..." };
        layout.AddChild(_statusLabel);
        layout.AddChild(new Label { Text = "Selecciona la carga del benchmark:" });

        var buttons = new HBoxContainer();
        layout.AddChild(buttons);
        foreach (int count in new[] { 50, 100, 200 })
        {
            int targetCount = count;
            var button = new Button
            {
                Text = $"{count} enemigos",
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            button.Pressed += () => SetEnemyCount(targetCount);
            buttons.AddChild(button);
        }
    }

    private void SetEnemyCount(int count)
    {
        if (count is < 0 or > 300)
            throw new ArgumentOutOfRangeException(nameof(count));

        foreach (EnemyController enemy in _enemies)
        {
            if (GodotObject.IsInstanceValid(enemy))
                enemy.QueueFree();
        }
        _enemies.Clear();

        PackedScene enemyScene = EnemyScene
            ?? throw new InvalidOperationException("FPS test runner enemy scene is unavailable.");
        _minimumSimulationTickInterval = int.MaxValue;
        _maximumSimulationTickInterval = 0;
        for (int index = 0; index < count; index++)
        {
            float angle = Mathf.Tau * index / Math.Max(count, 1);
            float radius = 12.0f + index % 13;
            EnemyController enemy = enemyScene.Instantiate<EnemyController>();
            enemy.Position = new Vector3(Mathf.Cos(angle) * radius, 0.0f, Mathf.Sin(angle) * radius);
            int simulationTickInterval = GetSimulationTickInterval(enemy.Position.LengthSquared());
            enemy.SetSimulationTickInterval(simulationTickInterval);
            _minimumSimulationTickInterval = Math.Min(
                _minimumSimulationTickInterval, simulationTickInterval);
            _maximumSimulationTickInterval = Math.Max(
                _maximumSimulationTickInterval, simulationTickInterval);
            AddChild(enemy);
            _enemies.Add(enemy);
        }

        if (count == 0)
            _minimumSimulationTickInterval = 0;
        if (_statusLabel is not null)
            _statusLabel.Text = $"FPS: midiendo...  |  Enemigos: {_enemies.Count}";
        GD.Print(
            $"[FPS TEST] Carga configurada: {_enemies.Count} enemigos; " +
            $"intervalos de simulacion {_minimumSimulationTickInterval}-{_maximumSimulationTickInterval}.");
    }

    private static int GetSimulationTickInterval(float distanceSquared)
    {
        return distanceSquared <= 625.0f ? 1
            : distanceSquared <= 2500.0f ? 2
            : distanceSquared <= 7225.0f ? 4
            : 8;
    }
}
