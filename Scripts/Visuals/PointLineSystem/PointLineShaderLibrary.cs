using System;
using Godot;

namespace Sinerys.Vision.Visuals.PointLineSystem;

public static class PointLineShaderLibrary
{
    private const string UnifiedShaderPath =
        "res://Shaders/PointLine/point_line_unified.gdshader";

    private static Shader? _unifiedShader;

    public static Shader LoadUnifiedShader()
    {
        _unifiedShader ??= GD.Load<Shader>(UnifiedShaderPath)
            ?? throw new InvalidOperationException(
                $"Unified point-line shader could not be loaded from '{UnifiedShaderPath}'.");
        return _unifiedShader;
    }

    public static void WarmUp() => _ = LoadUnifiedShader();
}
