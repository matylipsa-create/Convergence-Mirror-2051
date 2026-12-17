using Godot;

namespace Sinerys.Vision.World;

/// <summary>
/// AlluvionSnapshot is the single bridge between the Alluvion deformation
/// binder (AlluvionDeformationBinder) and downstream consumers. It is a
/// plain readonly struct: the constructor only
/// assigns fields (no validation). All validation/sanitization happens in
/// <see cref="Sanitize"/>.
/// </summary>
public readonly struct AlluvionSnapshot
{
    /// <summary>Intensity is clamped to 0..1.</summary>
    public float Intensity { get; }

    /// <summary>Direction X (normalized by Sanitize).</summary>
    public float DirX { get; }

    /// <summary>Direction Y (normalized by Sanitize).</summary>
    public float DirY { get; }

    /// <summary>Residual decay, always >= 0 after Sanitize.</summary>
    public float Decay { get; }

    public AlluvionSnapshot(float intensity, float dirX, float dirY, float decay)
    {
        Intensity = intensity;
        DirX = dirX;
        DirY = dirY;
        Decay = decay;
    }

    /// <summary>
    /// Sanitizes a raw snapshot:
    /// - Intensity: NaN/Infinity -> 0; otherwise clamped to 0..1.
    /// - Decay: NaN/Infinity or &lt; 0 -> 0.
    /// - DirX/DirY: NaN/Infinity -> (0,0) and Intensity = 0.
    /// - DirX == 0 and DirY == 0 with Intensity &gt; 0 -> Intensity = 0.
    /// - Non-zero direction vector is normalized.
    /// </summary>
    public static AlluvionSnapshot Sanitize(in AlluvionSnapshot raw)
    {
        float intensity = (float.IsNaN(raw.Intensity) || float.IsInfinity(raw.Intensity))
            ? 0.0f
            : Mathf.Clamp(raw.Intensity, 0.0f, 1.0f);

        float decay = (float.IsNaN(raw.Decay) || float.IsInfinity(raw.Decay) || raw.Decay < 0.0f)
            ? 0.0f
            : raw.Decay;

        float dirX = raw.DirX;
        float dirY = raw.DirY;
        if (float.IsNaN(dirX) || float.IsInfinity(dirX) || float.IsNaN(dirY) || float.IsInfinity(dirY))
        {
            dirX = 0.0f;
            dirY = 0.0f;
            intensity = 0.0f;
        }
        else if (dirX == 0.0f && dirY == 0.0f)
        {
            if (intensity > 0.0f)
                intensity = 0.0f;
        }
        else
        {
            float length = Mathf.Sqrt(dirX * dirX + dirY * dirY);
            if (float.IsNaN(length) || float.IsInfinity(length) || length <= 0.0f)
            {
                dirX = 0.0f;
                dirY = 0.0f;
                intensity = 0.0f;
            }
            else
            {
                dirX /= length;
                dirY /= length;
            }
        }

        return new AlluvionSnapshot(intensity, dirX, dirY, decay);
    }
}
