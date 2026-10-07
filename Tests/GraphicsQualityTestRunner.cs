using System;
using Godot;

namespace ConquerOfDarkness;

public partial class GraphicsQualityTestRunner : Node
{
    public override void _Ready()
    {
        AdaptiveGraphicsManager graphics = GetNode<AdaptiveGraphicsManager>("/root/AdaptiveGraphics");
        Viewport viewport = GetTree().Root;

        try
        {
            AssertHardwareCeiling(nameof(RenderingDevice.DeviceType.DiscreteGpu), 2);
            AssertHardwareCeiling(nameof(RenderingDevice.DeviceType.IntegratedGpu), 1);
            AssertHardwareCeiling(nameof(RenderingDevice.DeviceType.VirtualGpu), 0);
            AssertHardwareCeiling(nameof(RenderingDevice.DeviceType.Cpu), 0);
            AssertHardwareCeiling(nameof(RenderingDevice.DeviceType.Other), 0);
            AssertHardwareCeiling(string.Empty, 0);
            AssertHardwareCeiling("UnknownAdapter", 0);

            AssertTier(
                graphics,
                viewport,
                GraphicsQualityMode.Low,
                expectedScale: 0.8f,
                expectedMsaa: Viewport.Msaa.Disabled,
                expectedShadowAtlasSize: 1024);
            AssertTier(
                graphics,
                viewport,
                GraphicsQualityMode.Balanced,
                expectedScale: 1.0f,
                expectedMsaa: Viewport.Msaa.Disabled,
                expectedShadowAtlasSize: 2048);
            AssertTier(
                graphics,
                viewport,
                GraphicsQualityMode.High,
                expectedScale: 1.0f,
                expectedMsaa: Viewport.Msaa.Msaa2X,
                expectedShadowAtlasSize: 4096);

            graphics.SetQualityMode(GraphicsQualityMode.Auto);
            GD.Print("GRAPHICS_QUALITY_TEST_RESULT=PASS");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"GRAPHICS_QUALITY_TEST_RESULT=FAIL {exception.Message}");
            graphics.SetQualityMode(GraphicsQualityMode.Auto);
            GetTree().Quit(1);
        }
    }

    private static void AssertHardwareCeiling(string adapterType, int expectedCeiling)
    {
        int ceiling = AdaptiveGraphicsManager.GetHardwareCeiling(adapterType);
        if (ceiling != expectedCeiling)
        {
            throw new InvalidOperationException(
                $"Adapter '{adapterType}' quality ceiling was {ceiling}, expected {expectedCeiling}.");
        }
    }

    private static void AssertTier(
        AdaptiveGraphicsManager graphics,
        Viewport viewport,
        GraphicsQualityMode mode,
        float expectedScale,
        Viewport.Msaa expectedMsaa,
        int expectedShadowAtlasSize)
    {
        graphics.SetQualityMode(mode);

        if (!Mathf.IsEqualApprox(viewport.Scaling3DScale, expectedScale))
            throw new InvalidOperationException($"{mode} render scale was {viewport.Scaling3DScale}.");
        if (viewport.Msaa3D != expectedMsaa)
            throw new InvalidOperationException($"{mode} MSAA mode was {viewport.Msaa3D}.");
        if (viewport.PositionalShadowAtlasSize != expectedShadowAtlasSize)
        {
            throw new InvalidOperationException(
                $"{mode} shadow atlas was {viewport.PositionalShadowAtlasSize}.");
        }
    }
}
