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
        return WorldResponder.RecommendedConcurrentThreats(GetCampaignPressure());
    }

    public float GetSpawnInterval()
    {
        float interval = WorldResponder.RecommendedSpawnInterval(GetCampaignPressure());
        float scarcity = ConquerOfDarkness.Orchestrator.Instance?.Campaign?.ResourceScarcity ?? 0.0f;
        return interval * Mathf.Lerp(1.0f, 1.25f, scarcity);
    }

    private float GetCampaignPressure()
    {
        CampaignDirector? campaign = ConquerOfDarkness.Orchestrator.Instance?.Campaign;
        if (campaign is null)
        {
            return Tension.Value;
        }

        return Mathf.Clamp(
            Tension.Value * 0.55f +
            campaign.EnemyAggression * 0.3f +
            campaign.RegionalResistance * 0.15f,
            0.0f,
            1.0f);
    }
}
