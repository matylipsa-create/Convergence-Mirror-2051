using Godot;
using System.Collections.Generic;

namespace Sinerys.Vision.Systems;

[GlobalClass]
public partial class InputBuffer : Node
{
    [Export(PropertyHint.Range, "0.01,1.0,0.01")]
    public float BufferWindowSeconds { get; set; } = 0.15f;

    private readonly Dictionary<string, ulong> _lastPressTime = new();

    public void RegisterPress(string action)
    {
        if (string.IsNullOrWhiteSpace(action))
            return;

        _lastPressTime[action] = Time.GetTicksUsec();
    }

    public bool WasPressedRecently(string action)
    {
        if (!_lastPressTime.TryGetValue(action, out ulong pressedAt))
            return false;

        ulong now = Time.GetTicksUsec();
        ulong elapsedUsec = now >= pressedAt ? now - pressedAt : 0;
        return elapsedUsec <= (ulong)(Mathf.Max(0.0f, BufferWindowSeconds) * 1_000_000.0f);
    }

    public bool ConsumeIfPressedRecently(string action)
    {
        if (!WasPressedRecently(action))
        {
            _lastPressTime.Remove(action);
            return false;
        }

        _lastPressTime.Remove(action);
        return true;
    }

    public void Consume(string action)
    {
        _lastPressTime.Remove(action);
    }
}
