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
    private const double FrameSpikeThresholdMs = 50.0;
    private const double FrameSpikeLogIntervalSeconds = 1.0;
    private const double DensityScaleHysteresisSeconds = 2.0;

    private double _sampleElapsed;
    private int _stableSamples;
    private float _appliedDensityScale = 1.0f;
    private int _targetFramesPerSecond = TargetFramesPerSecond;
    private ulong _lastDensityScaleChangeTimeTicks;
    private int _framesAboveFiftyMilliseconds;
    private bool _frameSpikeLogWarned;

    public double FramesPerSecond { get; private set; }
    public double FrameTimeMilliseconds { get; private set; }
    public double PhysicsTimeMilliseconds { get; private set; }
    public long ManagedMemoryBytes { get; private set; }
    public float SwarmDensityScale => _appliedDensityScale;
    public int FramesAboveFiftyMilliseconds => _framesAboveFiftyMilliseconds;

    public override void _Ready()
    {
        _targetFramesPerSecond = TargetFramesPerSecond;
        Engine.MaxFps = _targetFramesPerSecond;
        PointLineShaderLibrary.WarmUp();
        GD.Print(
            $"[PerformanceMonitor] Frame cap set to {TargetFramesPerSecond} FPS; " +
            "VSync remains controlled by the project/display settings.");
    }

    public void SetTargetFps(int framesPerSecond)
    {
        if (framesPerSecond <= 0)
        {
            framesPerSecond = TargetFramesPerSecond;
        }

        _targetFramesPerSecond = framesPerSecond;
        Engine.MaxFps = framesPerSecond;
        GD.Print($"[PerformanceMonitor] Frame cap set to {framesPerSecond} FPS by performance profile.");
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

        if (FrameTimeMilliseconds > FrameSpikeThresholdMs)
        {
            _framesAboveFiftyMilliseconds++;
            if (!_frameSpikeLogWarned)
            {
                _frameSpikeLogWarned = true;
                GD.Print(
                    $"[PerformanceMonitor] Frame spike detected: frame_time={FrameTimeMilliseconds:F2} ms exceeded {FrameSpikeThresholdMs:F1} ms " +
                    $"(fps={FramesPerSecond:F1}); swarm density scale={_appliedDensityScale:F2}.");
            }
        }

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
        ulong nowTicks = Time.GetTicksMsec();
        if (nowTicks - _lastDensityScaleChangeTimeTicks < (ulong)(DensityScaleHysteresisSeconds * 1000.0))
        {
            GD.Print(
                $"[PerformanceMonitor] Swarm density scale change to {scale:F2} deferred by hysteresis " +
                $"(applied={_appliedDensityScale:F2}).");
            return;
        }

        _lastDensityScaleChangeTimeTicks = nowTicks;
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
