using System;

namespace Sinerys.Vision.Core.Payloads;

public sealed class MissionResultPayload
{
    public int SchemaVersion { get; set; } = 1;
    public string Mode { get; set; } = string.Empty;
    public int MissionId { get; set; } = -1;
    public int CampaignNodeId { get; set; } = -1;
    public bool Success { get; set; }
    public int Score { get; set; }
    public int Scrap { get; set; }
    public int WaveReached { get; set; }

    public void Validate()
    {
        if (SchemaVersion != 1)
            throw new ArgumentOutOfRangeException(nameof(SchemaVersion));
        if (string.IsNullOrWhiteSpace(Mode))
            throw new ArgumentException("Mission result mode is required.", nameof(Mode));
        if (MissionId < -1 || CampaignNodeId < -1 || Score < 0 || Scrap < 0 || WaveReached < 0)
            throw new ArgumentOutOfRangeException(nameof(MissionId));
    }
}
