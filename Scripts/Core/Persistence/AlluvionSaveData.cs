using System;
using Sinerys.Vision.World;

namespace Sinerys.Core.Persistence;

/// <summary>
/// Persistence for the explicitly represented Alluvion numeric snapshot.
/// Missing values in old saves fall back to neutral zero values.
/// </summary>
public sealed class AlluvionSaveData
{
    public float Intensity { get; set; }
    public float DirX { get; set; }
    public float DirY { get; set; }
    public float Decay { get; set; }

    public AlluvionSaveData Clone()
    {
        var clone = new AlluvionSaveData
        {
            Intensity = Intensity,
            DirX = DirX,
            DirY = DirY,
            Decay = Decay
        };
        clone.Sanitize();
        return clone;
    }

    /// <summary>Sanitizes numeric values, validates the mode and removes invalid/duplicate IDs.</summary>
    public void Sanitize()
    {
        var raw = new AlluvionSnapshot(Intensity, DirX, DirY, Decay);
        AlluvionSnapshot clean = AlluvionSnapshot.Sanitize(in raw);
        Intensity = clean.Intensity;
        DirX = clean.DirX;
        DirY = clean.DirY;
        Decay = clean.Decay;
    }
}
