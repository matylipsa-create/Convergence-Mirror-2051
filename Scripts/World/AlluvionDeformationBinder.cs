using System;
using Godot;

namespace Sinerys.Vision.World;

/// <summary>
/// Publishes explicitly configured Alluvion state once per process frame.
/// No time-based decay or deformation rate is applied because no rate is
/// defined by the project data.
/// </summary>
public partial class AlluvionDeformationBinder : Node
{
    private float _baseIntensity;
    private float _directionX;
    private float _directionY;
    private float _decay;

    public event Action<AlluvionSnapshot>? SnapshotWritten;

    /// <summary>Latest sanitized snapshot written this frame.</summary>
    public AlluvionSnapshot CurrentSnapshot { get; private set; }

    public override void _Process(double delta) => PublishSnapshot();

    public void PublishSnapshot()
    {
        var raw = new AlluvionSnapshot(_baseIntensity, _directionX, _directionY, _decay);
        AlluvionSnapshot snapshot = AlluvionSnapshot.Sanitize(in raw);
        CurrentSnapshot = snapshot;
        SnapshotWritten?.Invoke(snapshot);
    }

    public void SetBaseIntensity(float intensity) => _baseIntensity = Mathf.Clamp(intensity, 0.0f, 1.0f);
    public void SetDecay(float decay) => _decay = decay;
    public void SetDirection(float dirX, float dirY)
    {
        _directionX = dirX;
        _directionY = dirY;
    }

}
