using System;
using Godot;
using Convergence.Binders;

namespace ConquerOfDarkness;

public enum PerformanceProfile
{
    Boost60,
    Boost90,
    Fps120Plus,
    MaxQuality
}

public partial class HardwareCapabilityDetector : Node
{
    public const long MaxQualityMemoryBytes = 32L * 1024L * 1024L * 1024L;
    public const long Boost90MemoryBytes = 8L * 1024L * 1024L * 1024L;
    public const long Boost60MemoryBytes = 8L * 1024L * 1024L * 1024L;

    private const int LowEndMemoryMb = 8192;
    private const int HighEndMemoryMb = 32768;
    private const int Fps120PlusMemoryMb = 16384;

    public override void _Ready()
    {
        DetectHardware();
        ApplyRecommendedProfile();
    }

    public void DetectHardware()
    {
        long physicalMemoryBytes = 0L;
        try
        {
            Godot.Collections.Dictionary memoryInfo = OS.GetMemoryInfo();
            if (memoryInfo is not null &&
                memoryInfo.TryGetValue("physical", out Variant physicalVariant) &&
                (physicalVariant.VariantType == Variant.Type.Int || physicalVariant.VariantType == Variant.Type.Float))
            {
                physicalMemoryBytes = (long)physicalVariant.AsDouble();
            }
        }
        catch (Exception exception)
        {
            GD.Print($"[HardwareCapability] Memory detection failed: {exception.Message}");
        }

        if (physicalMemoryBytes <= 0L)
        {
            GD.PushWarning(
                "[HardwareCapability] Physical memory could not be detected; using the conservative low-end profile.");
        }

        SystemMemoryMb = Mathf.Max(0, (int)(physicalMemoryBytes / (1024.0 * 1024.0)));
        ProcessorCount = OS.GetProcessorCount();
        VideoAdapterName = RenderingServer.GetVideoAdapterName();
        VideoAdapterType = RenderingServer.GetVideoAdapterType().ToString();
        string renderingMethod = ProjectSettings.GetSetting("rendering/renderer/rendering_method", "gl_compatibility").AsString();
        IsCompatibilityRenderer = renderingMethod == "gl_compatibility";

        IsHighEnd = SystemMemoryMb >= HighEndMemoryMb && IsDiscreteGpu(VideoAdapterType);
        RecommendedProfile = RecommendProfile();

        GD.Print(
            $"[HardwareCapability] memory={SystemMemoryMb}MB, cpus={ProcessorCount}, adapter='{VideoAdapterName}', " +
            $"type={VideoAdapterType}, renderer={renderingMethod}, high_end={IsHighEnd}, profile={RecommendedProfile}.");
    }

    public PerformanceProfile RecommendProfile()
    {
        if (IsHighEnd)
        {
            return PerformanceProfile.MaxQuality;
        }

        if (SystemMemoryMb <= LowEndMemoryMb || IsCompatibilityRenderer || !IsDiscreteGpu(VideoAdapterType))
        {
            return PerformanceProfile.Boost60;
        }

        if (SystemMemoryMb >= Fps120PlusMemoryMb)
        {
            return PerformanceProfile.Fps120Plus;
        }

        return PerformanceProfile.Boost90;
    }

    public void ApplyRecommendedProfile()
    {
        PerformanceProfile profile = RecommendedProfile;
        int targetFramesPerSecond = GetFrameRateForProfile(profile);
        GraphicsQualityMode qualityMode = GetQualityModeForProfile(profile);

        PerformanceMonitor? performanceMonitor = GetTree().Root.GetNodeOrNull("/root/PerformanceMonitor") as PerformanceMonitor;
        AdaptiveGraphicsManager? adaptiveGraphics = GetTree().Root.GetNodeOrNull("/root/AdaptiveGraphics") as AdaptiveGraphicsManager;
        ArtbinderSynapseAgent? artbinder = GetTree().Root.GetNodeOrNull("/root/AIOrchestrator/ArtbinderSynapseAgent") as ArtbinderSynapseAgent;

        performanceMonitor?.SetTargetFps(targetFramesPerSecond);
        adaptiveGraphics?.SetQualityMode(qualityMode);
        artbinder?.SetLowFpsThreshold(GetLowFpsThresholdForProfile(profile));

        GD.Print(
            $"[HardwareCapability] Recommended profile={profile}, target_fps={targetFramesPerSecond}, " +
            $"quality_mode={qualityMode}, low_fps_threshold={GetLowFpsThresholdForProfile(profile):F0}.");
    }

    public static int GetFrameRateForProfile(PerformanceProfile profile)
    {
        return profile switch
        {
            PerformanceProfile.Boost60 => 60,
            PerformanceProfile.Boost90 => 90,
            PerformanceProfile.Fps120Plus => 120,
            PerformanceProfile.MaxQuality => 120,
            _ => 120
        };
    }

    public static GraphicsQualityMode GetQualityModeForProfile(PerformanceProfile profile)
    {
        return profile switch
        {
            PerformanceProfile.Boost60 => GraphicsQualityMode.Low,
            PerformanceProfile.Boost90 => GraphicsQualityMode.Balanced,
            PerformanceProfile.Fps120Plus => GraphicsQualityMode.Balanced,
            PerformanceProfile.MaxQuality => GraphicsQualityMode.High,
            _ => GraphicsQualityMode.Auto
        };
    }

    public static float GetLowFpsThresholdForProfile(PerformanceProfile profile)
    {
        return profile switch
        {
            PerformanceProfile.Boost60 => 60.0f,
            PerformanceProfile.Boost90 => 45.0f,
            PerformanceProfile.Fps120Plus => 60.0f,
            PerformanceProfile.MaxQuality => 50.0f,
            _ => 60.0f
        };
    }

    public static bool IsDiscreteGpu(string adapterType)
    {
        if (string.IsNullOrWhiteSpace(adapterType))
        {
            return false;
        }

        return adapterType.Equals(nameof(RenderingDevice.DeviceType.DiscreteGpu), StringComparison.OrdinalIgnoreCase);
    }

    public int SystemMemoryMb { get; private set; }

    public int ProcessorCount { get; private set; }

    public string VideoAdapterName { get; private set; } = "Unknown";

    public string VideoAdapterType { get; private set; } = "Other";

    public bool IsHighEnd { get; private set; }

    public bool IsCompatibilityRenderer { get; private set; }

    public PerformanceProfile RecommendedProfile { get; private set; } = PerformanceProfile.Boost60;
}
