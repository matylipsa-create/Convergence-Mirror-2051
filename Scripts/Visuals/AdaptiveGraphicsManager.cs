using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum GraphicsQualityMode
{
    Auto,
    Low,
    Balanced,
    High
}

public partial class AdaptiveGraphicsManager : Node
{
    private const double TargetFrameSeconds = 1.0 / 60.0;
    private const double SampleIntervalSeconds = 1.0;
    private const int SlowSamplesBeforeDowngrade = 3;
    private const int FastSamplesBeforeUpgrade = 10;
    private const double SlowFrameThreshold = TargetFrameSeconds * 1.1;
    private const double FastFrameThreshold = TargetFrameSeconds * 0.75;
    private const double MinimumStableFps = 54.0;

    private readonly Dictionary<ulong, bool> _originalLightShadows = new();
    private GraphicsQualityMode _qualityMode = GraphicsQualityMode.Auto;
    private int _hardwareCeiling;
    private int _currentTier;
    private double _sampleTimer;
    private double _smoothedFrameSeconds;
    private int _slowSamples;
    private int _fastSamples;
    private bool _hasFrameSample;
    private bool _isCompatibilityRenderer;

    public GraphicsQualityMode QualityMode => _qualityMode;

    public string VideoAdapterName { get; private set; } = "Unknown";

    public string VideoAdapterType { get; private set; } = "Other";

    public override void _Ready()
    {
        string renderingMethod = ProjectSettings
            .GetSetting("rendering/renderer/rendering_method", "gl_compatibility")
            .AsString();
        _isCompatibilityRenderer = renderingMethod == "gl_compatibility";
        VideoAdapterName = RenderingServer.GetVideoAdapterName();
        VideoAdapterType = RenderingServer.GetVideoAdapterType().ToString();
        _hardwareCeiling = GetHardwareCeiling(VideoAdapterType);
        if (_isCompatibilityRenderer)
            _hardwareCeiling = 0;
        _currentTier = _hardwareCeiling;

        ApplyQuality();
        GD.Print(
            $"[Graphics] Adapter='{VideoAdapterName}', type={VideoAdapterType}, " +
            $"renderer={renderingMethod}, mode={_qualityMode}, tier={GetTierName(_currentTier)}. " +
            "Auto mode uses adapter class and frame time; Godot does not expose total VRAM capacity portably.");
    }

    public override void _Process(double delta)
    {
        if (_qualityMode != GraphicsQualityMode.Auto)
            return;

        _sampleTimer += delta;
        if (_sampleTimer < SampleIntervalSeconds)
            return;

        _sampleTimer %= SampleIntervalSeconds;
        double frameSeconds = Performance.GetMonitor(Performance.Monitor.TimeProcess);
        double framesPerSecond = Performance.GetMonitor(Performance.Monitor.TimeFps);
        if (!double.IsFinite(frameSeconds) || frameSeconds <= 0.0)
            return;

        _smoothedFrameSeconds = _hasFrameSample
            ? _smoothedFrameSeconds * 0.8 + frameSeconds * 0.2
            : frameSeconds;
        _hasFrameSample = true;

        bool frameRateIsLow = framesPerSecond > 0.0 && framesPerSecond < MinimumStableFps;
        bool frameRateIsStable = framesPerSecond <= 0.0 || framesPerSecond >= MinimumStableFps;
        if (_smoothedFrameSeconds > SlowFrameThreshold || frameRateIsLow)
        {
            _slowSamples++;
            _fastSamples = 0;
            if (_slowSamples >= SlowSamplesBeforeDowngrade && _currentTier > 0)
            {
                _currentTier--;
                _slowSamples = 0;
                ApplyQuality();
            }
        }
        else if (_smoothedFrameSeconds < FastFrameThreshold && frameRateIsStable)
        {
            _fastSamples++;
            _slowSamples = 0;
            if (_fastSamples >= FastSamplesBeforeUpgrade && _currentTier < _hardwareCeiling)
            {
                _currentTier++;
                _fastSamples = 0;
                ApplyQuality();
            }
        }
        else
        {
            _slowSamples = 0;
            _fastSamples = 0;
        }
    }

    public void SetQualityMode(GraphicsQualityMode mode)
    {
        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode), "Unsupported graphics quality mode.");

        _qualityMode = mode;
        _slowSamples = 0;
        _fastSamples = 0;
        _hasFrameSample = false;
        _currentTier = mode switch
        {
            GraphicsQualityMode.Low => 0,
            GraphicsQualityMode.Balanced => 1,
            GraphicsQualityMode.High => 2,
            _ => _hardwareCeiling
        };

        ApplyQuality();
    }

    internal static int GetHardwareCeiling(string adapterType)
    {
        if (string.IsNullOrWhiteSpace(adapterType))
            return 0;

        if (adapterType.Equals(nameof(RenderingDevice.DeviceType.DiscreteGpu), StringComparison.OrdinalIgnoreCase))
            return 2;

        if (adapterType.Equals(nameof(RenderingDevice.DeviceType.IntegratedGpu), StringComparison.OrdinalIgnoreCase))
            return 1;

        if (adapterType.Equals(nameof(RenderingDevice.DeviceType.VirtualGpu), StringComparison.OrdinalIgnoreCase) ||
            adapterType.Equals(nameof(RenderingDevice.DeviceType.Cpu), StringComparison.OrdinalIgnoreCase) ||
            adapterType.Equals(nameof(RenderingDevice.DeviceType.Other), StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return 0;
    }

    private void ApplyQuality()
    {
        SceneTree tree = GetTree();
        if (tree is null)
            return;

        Viewport viewport = tree.Root;
        _currentTier = Mathf.Clamp(_currentTier, 0, 2);
        viewport.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
        viewport.Scaling3DScale = _currentTier switch
        {
            0 => 0.8f,
            1 => 1.0f,
            _ => 1.0f
        };
        viewport.Msaa3D = _currentTier == 2
            ? Viewport.Msaa.Msaa2X
            : Viewport.Msaa.Disabled;
        viewport.PositionalShadowAtlasSize = _currentTier switch
        {
            0 => 1024,
            1 => 2048,
            _ => 4096
        };
        ApplyLightShadows();
        GD.Print($"[Graphics] Quality tier changed to {GetTierName(_currentTier)}.");
    }

    private void ApplyLightShadows()
    {
        var activeLightIds = new HashSet<ulong>();
        foreach (Node node in GetTree().Root.FindChildren("*", "Light3D", recursive: true, owned: false))
        {
            if (node is not Light3D light)
                continue;

            ulong instanceId = light.GetInstanceId();
            activeLightIds.Add(instanceId);
            if (!_originalLightShadows.TryGetValue(instanceId, out bool originalShadowSetting))
            {
                originalShadowSetting = light.ShadowEnabled;
                _originalLightShadows.Add(instanceId, originalShadowSetting);
            }

            light.ShadowEnabled = _currentTier > 0 && originalShadowSetting;
        }

        foreach (ulong lightId in new List<ulong>(_originalLightShadows.Keys))
        {
            if (!activeLightIds.Contains(lightId))
                _originalLightShadows.Remove(lightId);
        }
    }

    private static string GetTierName(int tier) => tier switch
    {
        0 => "Low",
        1 => "Balanced",
        _ => "High"
    };
}
