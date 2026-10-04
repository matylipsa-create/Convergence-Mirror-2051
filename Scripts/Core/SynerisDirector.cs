using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class SynerisDirector : Node
{
    public TensionManager Tension { get; } = new();
    public EvolisEthics Ethics { get; } = new();
    public SocialField Social { get; } = new();
    public WorldResponder WorldResponder { get; } = new();
    public WorldMemory WorldMemory { get; } = new();

    private Orchestrator? _orchestrator;

    public void Bind(Orchestrator orchestrator)
    {
        _orchestrator = orchestrator;
        Tension.SetValue(orchestrator.CrisisTension);
    }

    public void ProcessObservation(in SynerisObservation observation)
    {
        Ethics.Observe(observation);
        Social.Observe(observation);
        WorldMemory.Remember(observation);

        float updatedTension = Tension.ApplyObservation(observation);
        if (_orchestrator is not null &&
            !Mathf.IsEqualApprox(updatedTension, _orchestrator.CrisisTension))
        {
            _orchestrator.SetCrisisTension(updatedTension);
        }

        if (observation.Kind == SynerisObservationKind.WorldEvent)
        {
            _orchestrator?.RaiseGameEvent(observation.Tag, Variant.From(observation.Intensity));
        }
    }

    public int GetThreatBudget()
    {
        return WorldResponder.RecommendedConcurrentThreats(Tension.Value);
    }

    public float GetSpawnInterval()
    {
        return WorldResponder.RecommendedSpawnInterval(Tension.Value);
    }
}
