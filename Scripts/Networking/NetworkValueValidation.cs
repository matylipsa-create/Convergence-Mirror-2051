using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public static class NetworkValueValidation
{
    public static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.X) &&
            float.IsFinite(value.Y) &&
            float.IsFinite(value.Z);
    }

    public static bool IsFinite(Quaternion value)
    {
        return float.IsFinite(value.X) &&
            float.IsFinite(value.Y) &&
            float.IsFinite(value.Z) &&
            float.IsFinite(value.W);
    }

    public static bool IsFinite(float value)
    {
        return float.IsFinite(value);
    }
}

public sealed class RpcRejectionTracker
{
    public const int MaximumRejections = 50;
    public const ulong WindowMilliseconds = 10_000;

    private readonly Dictionary<long, Queue<ulong>> _rejections = new();

    public bool RecordRejection(long peerId, ulong timestamp)
    {
        if (peerId <= 1)
        {
            return false;
        }

        if (!_rejections.TryGetValue(peerId, out Queue<ulong>? timestamps))
        {
            timestamps = new Queue<ulong>();
            _rejections.Add(peerId, timestamps);
        }

        while (timestamps.Count > 0 &&
            timestamp >= timestamps.Peek() &&
            timestamp - timestamps.Peek() > WindowMilliseconds)
        {
            timestamps.Dequeue();
        }

        timestamps.Enqueue(timestamp);
        if (timestamps.Count < MaximumRejections)
        {
            return false;
        }

        _rejections.Remove(peerId);
        return true;
    }

    public void RemovePeer(long peerId)
    {
        _rejections.Remove(peerId);
    }

    public void Clear()
    {
        _rejections.Clear();
    }
}
