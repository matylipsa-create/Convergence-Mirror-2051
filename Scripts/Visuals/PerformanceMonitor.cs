using System;
using Godot;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace ConquerOfDarkness;

public partial class PerformanceMonitor : Node
{
    private const int TargetFramesPerSecond = 120;
    private const double SampleIntervalSeconds = 0.5;
    private const double MinimumStableFramesPerSecond = 90.0;
    private const double RecoveryFramesPerSecond = 100.0;
    private const int StableSamplesBeforeRecovery = 8;

    private double _sampleElapsed;
    private int _stableSamples;
    private float _appliedDensityScale = 1.0f;

    public double FramesPerSecond { get; private set; }
    public double FrameTimeMilliseconds { get; private set; }
    public double PhysicsTimeMilliseconds { get; private set; }
    public long ManagedMemoryBytes { get; private set; }
    public float SwarmDensityScale => _appliedDensityScale;

    public override void _Ready()
    {
        Engine.MaxFps = TargetFramesPerSecond;
        PointLineShaderLibrary.WarmUp();
        GD.Print(
            $"[PerformanceMonitor] Frame cap set to {TargetFramesPerSecond} FPS; " +
            "VSync remains controlled by the project/display settings.");
    }

    public override void _Process(double delta)
    {
        _sampleElapsed += delta;
        if (_sampleElapsed < SampleIntervalSeconds)
            return;

        _sampleElapsed %= SampleIntervalSeconds;
        FramesPerSecond = Performance.GetMonitor(Performance.Monitor.TimeFps);
        FrameTimeMilliseconds =
            Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0;
        PhysicsTimeMilliseconds =
            Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000.0;
        ManagedMemoryBytes = GC.GetTotalMemory(forceFullCollection: false);

        if (FramesPerSecond > 0.0 &&
            FramesPerSecond < MinimumStableFramesPerSecond)
        {
            _stableSamples = 0;
            float densityScale = FramesPerSecond < 60.0 ? 0.50f : 0.75f;
            if (!Mathf.IsEqualApprox(_appliedDensityScale, densityScale))
                ApplyDensityScale(densityScale);
            return;
        }

        if (FramesPerSecond >= RecoveryFramesPerSecond)
        {
            _stableSamples++;
            if (_stableSamples >= StableSamplesBeforeRecovery &&
                !Mathf.IsEqualApprox(_appliedDensityScale, 1.0f))
            {
                ApplyDensityScale(1.0f);
            }
        }
        else
        {
            _stableSamples = 0;
        }
    }

    private void ApplyDensityScale(float scale)
    {
        _appliedDensityScale = scale;
        foreach (Node node in GetTree().GetNodesInGroup("FluidSwarms"))
        {
            if (node is FluidSwarmController swarm &&
                GodotObject.IsInstanceValid(swarm))
            {
                swarm.SetPerformanceDensityScale(scale);
            }
        }

        GD.Print(
            $"[PerformanceMonitor] FPS={FramesPerSecond:F0}, frame={FrameTimeMilliseconds:F2} ms, " +
            $"physics={PhysicsTimeMilliseconds:F2} ms, managed memory={ManagedMemoryBytes / (1024.0 * 1024.0):F1} MiB; " +
            $"swarm density scale={scale:F2}.");
    }
}
