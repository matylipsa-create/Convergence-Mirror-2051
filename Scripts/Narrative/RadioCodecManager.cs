using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.Narrative;

public partial class RadioCodecManager : Node
{
    [Signal]
    public delegate void TransmissionStartedEventHandler(string sender, string message);

    [Signal]
    public delegate void RouteChangedEventHandler(string newRouteId, string reason);

    private readonly Queue<CodecMessage> _transmissionQueue = new();
    private bool _isTransmitting;

    public bool IsTransmitting => _isTransmitting;
    public int PendingTransmissions => _transmissionQueue.Count;

    public struct CodecMessage
    {
        public string Sender { get; set; }
        public string Text { get; set; }
        public string TargetRouteOverride { get; set; }
    }

    public void QueueBroadcast(string sender, string text, string routeOverride = "")
    {
        if (string.IsNullOrWhiteSpace(sender))
        {
            sender = "Command";
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _transmissionQueue.Enqueue(new CodecMessage
        {
            Sender = sender.Trim(),
            Text = text.Trim(),
            TargetRouteOverride = routeOverride?.Trim() ?? string.Empty
        });

        if (!_isTransmitting)
        {
            ProcessNextTransmission();
        }
    }

    public void FlushQueue()
    {
        _transmissionQueue.Clear();
        _isTransmitting = false;
    }

    private void ProcessNextTransmission()
    {
        if (_transmissionQueue.Count == 0)
        {
            _isTransmitting = false;
            return;
        }

        CodecMessage message = _transmissionQueue.Dequeue();
        _isTransmitting = true;

        EmitSignal(SignalName.TransmissionStarted, message.Sender, message.Text);

        if (!string.IsNullOrWhiteSpace(message.TargetRouteOverride))
        {
            EmitSignal(SignalName.RouteChanged, message.TargetRouteOverride, message.Text);
        }

        if (_transmissionQueue.Count == 0)
        {
            _isTransmitting = false;
            return;
        }

        CallDeferred(nameof(ProcessNextTransmission));
    }
}
