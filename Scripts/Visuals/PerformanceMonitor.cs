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
    private const double LowDensityEnterFramesPerSecond = 58.0;
    private const double LowDensityExitFramesPerSecond = 62.0;
    private const double FrameSpikeThresholdMs = 50.0;
    private const double DensityScaleHysteresisSeconds = 2.0;

    private double _sampleElapsed;
    private double _densityScaleHoldRemaining;
    private int _stableSamples;
    private float _appliedDensityScale = 1.0f;
    private int _targetFramesPerSecond = TargetFramesPerSecond;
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
        _densityScaleHoldRemaining = Math.Max(0.0, _densityScaleHoldRemaining - delta);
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
                LogFrameSpike();
            }
        }

        if (FramesPerSecond > 0.0 && FramesPerSecond < RecoveryFramesPerSecond)
        {
            _stableSamples = 0;
            if (FramesPerSecond < MinimumStableFramesPerSecond)
            {
                TryApplyDensityScale(SelectDegradedDensityScale(
                    FramesPerSecond,
                    _appliedDensityScale));
            }
            else if (_appliedDensityScale <= 0.50f &&
                     FramesPerSecond >= LowDensityExitFramesPerSecond)
            {
                TryApplyDensityScale(0.75f);
            }
            return;
        }

        if (FramesPerSecond >= RecoveryFramesPerSecond)
        {
            _stableSamples++;
            if (_stableSamples >= StableSamplesBeforeRecovery &&
                !Mathf.IsEqualApprox(_appliedDensityScale, 1.0f))
            {
                TryApplyDensityScale(1.0f);
            }
        }
        else
        {
            _stableSamples = 0;
        }
    }

    internal static float SelectDegradedDensityScale(double framesPerSecond, float appliedScale)
    {
        if (framesPerSecond <= LowDensityEnterFramesPerSecond)
            return 0.50f;
        if (framesPerSecond >= LowDensityExitFramesPerSecond)
            return 0.75f;
        return appliedScale <= 0.50f ? 0.50f : 0.75f;
    }

    private void TryApplyDensityScale(float scale)
    {
        if (Mathf.IsEqualApprox(_appliedDensityScale, scale))
            return;
        if (scale > _appliedDensityScale && _densityScaleHoldRemaining > 0.0)
            return;

        _appliedDensityScale = scale;
        _densityScaleHoldRemaining = DensityScaleHysteresisSeconds;
        foreach (Node node in GetTree().GetNodesInGroup("FluidSwarms"))
        {
            if (node is FluidSwarmController swarm &&
                GodotObject.IsInstanceValid(swarm))
            {
                swarm.SetPerformanceDensityScale(scale);
            }
        }

        LogDensityScaleChange(scale);
    }

    private void LogFrameSpike()
    {
        GD.Print(
            $"[PerformanceMonitor] Frame spike detected: frame_time={FrameTimeMilliseconds:F2} ms exceeded {FrameSpikeThresholdMs:F1} ms " +
            $"(fps={FramesPerSecond:F1}); swarm density scale={_appliedDensityScale:F2}.");
    }

    private void LogDensityScaleChange(float scale)
    {
        GD.Print(
            $"[PerformanceMonitor] FPS={FramesPerSecond:F0}, frame={FrameTimeMilliseconds:F2} ms, " +
            $"physics={PhysicsTimeMilliseconds:F2} ms, managed memory={ManagedMemoryBytes / (1024.0 * 1024.0):F1} MiB; " +
            $"swarm density scale={scale:F2}.");
    }
}
