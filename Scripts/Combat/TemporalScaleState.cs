using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public sealed class TemporalScaleState
{
    private readonly Dictionary<ulong, float> _sources = new();

    public float Scale
    {
        get
        {
            float scale = 1.0f;
            foreach (float sourceScale in _sources.Values)
            {
                scale *= sourceScale;
            }

            return Mathf.Clamp(scale, 0.05f, 1.0f);
        }
    }

    public void Set(ulong sourceId, float scale)
    {
        _sources[sourceId] = Mathf.Clamp(scale, 0.05f, 1.0f);
    }

    public void Remove(ulong sourceId)
    {
        _sources.Remove(sourceId);
    }
}

public interface ITemporalAffectable
{
    void SetTemporalScale(ulong sourceId, float scale);
    void RemoveTemporalScale(ulong sourceId);
}
