using System;

namespace Sinerys.Vision.Core.Payloads;

public enum CampaignNodeStage
{
    Bonus,
    LandingZone,
    TacticalMission
}

public sealed class CampaignNodeFlowPayload
{
    public int SchemaVersion { get; set; } = 1;
    public int NodeId { get; set; }
    public int MissionIndex { get; set; }
    public int Difficulty { get; set; } = 1;
    public CampaignNodeStage Stage { get; set; } = CampaignNodeStage.Bonus;
    public int BonusScore { get; set; }
    public int BonusScrap { get; set; }

    public void Validate()
    {
        if (SchemaVersion != 1)
            throw new ArgumentOutOfRangeException(nameof(SchemaVersion));
        if (NodeId < 0 || MissionIndex < 0)
            throw new ArgumentOutOfRangeException(nameof(NodeId));
        if (Difficulty is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(Difficulty));
        if (!Enum.IsDefined(Stage))
            throw new ArgumentOutOfRangeException(nameof(Stage));
        if (BonusScore < 0 || BonusScrap < 0)
            throw new ArgumentOutOfRangeException(nameof(BonusScore));
    }
}
