using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class SynerisDaemon : Node
{
    private const int QueueCapacity = 128;
    private const int MaxEventsPerFrame = 16;
    private readonly SynerisObservation[] _queue = new SynerisObservation[QueueCapacity];
    private SynerisDirector? _director;
    private int _readIndex;
    private int _writeIndex;
    private int _queuedCount;

    public void Bind(SynerisDirector director)
    {
        _director = director;
    }

    public bool Enqueue(in SynerisObservation observation)
    {
        if (_queuedCount == QueueCapacity)
        {
            GD.PushWarning("Syneris daemon observation queue is full; observation was rejected.");
            return false;
        }

        _queue[_writeIndex] = observation;
        _writeIndex = (_writeIndex + 1) % QueueCapacity;
        _queuedCount++;
        return true;
    }

    public override void _Process(double delta)
    {
        if (_director is null)
        {
            return;
        }

        int processed = 0;
        while (_queuedCount > 0 && processed < MaxEventsPerFrame)
        {
            SynerisObservation observation = _queue[_readIndex];
            _readIndex = (_readIndex + 1) % QueueCapacity;
            _queuedCount--;
            _director.ProcessObservation(observation);
            processed++;
        }
    }
}
