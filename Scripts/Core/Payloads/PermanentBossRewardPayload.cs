using System;
using System.Collections.Generic;
using ConquerOfDarkness;

namespace Sinerys.Vision.Core.Payloads;

public sealed class PermanentBossRewardPayload
{
    public int SchemaVersion { get; set; } = 1;
    public string Mode { get; set; } = string.Empty;
    public string BossId { get; set; } = string.Empty;
    public string RewardId { get; set; } = string.Empty;
    public int DefeatCount { get; set; }
    public int HighestWave { get; set; }
    public string PassiveUpgradeId { get; set; } = string.Empty;

    public void Validate()
    {
        if (SchemaVersion != 1 || string.IsNullOrWhiteSpace(Mode) ||
            string.IsNullOrWhiteSpace(BossId) || string.IsNullOrWhiteSpace(RewardId) ||
            DefeatCount < 1 || HighestWave is < 0 or > 1000 ||
            PassiveUpgradeId is not ("" or "vitality" or "weapon_calibration" or "field_training"))
            throw new ArgumentException("Permanent boss reward payload is invalid.");
    }
}

public sealed class PermanentBossRewardLedgerPayload
{
    public int SchemaVersion { get; set; } = 1;
    public List<PermanentBossRewardPayload> Rewards { get; set; } = new();

    public void Validate()
    {
        if (SchemaVersion != 1 || Rewards is null)
            throw new ArgumentException("Permanent reward ledger payload is invalid.");
        var rewardIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (PermanentBossRewardPayload reward in Rewards)
        {
            if (reward is null || !rewardIds.Add(reward.RewardId))
                throw new ArgumentException("Permanent reward ledger contains a duplicate or null reward.");
            reward.Validate();
        }
    }
}

public sealed class ModeEventPayload
{
    public int SchemaVersion { get; set; } = 1;
    public string EventType { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = string.Empty;

    public void Validate()
    {
        if (SchemaVersion != 1 || string.IsNullOrWhiteSpace(EventType) ||
            string.IsNullOrWhiteSpace(PayloadJson))
            throw new ArgumentException("Mode event payload is invalid.");
    }
}

public sealed class ModeBossEventPayload
{
    public int SchemaVersion { get; set; } = 1;
    public string Mode { get; set; } = string.Empty;
    public string BossId { get; set; } = string.Empty;
    public int TeamIndex { get; set; } = -1;
    public bool Defeated { get; set; }
    public string RewardId { get; set; } = string.Empty;

    public void Validate()
    {
        if (SchemaVersion != 1 || string.IsNullOrWhiteSpace(Mode) ||
            string.IsNullOrWhiteSpace(BossId) || TeamIndex is < -1 or > 3 ||
            (Defeated && string.IsNullOrWhiteSpace(RewardId)))
            throw new ArgumentException("Mode boss event payload is invalid.");
    }
}

public sealed class HordeSquadCommandPayload
{
    public int SchemaVersion { get; set; } = 1;
    public SquadRole Role { get; set; } = SquadRole.Support;
    public bool Retreat { get; set; }

    public void Validate()
    {
        if (SchemaVersion != 1 || !Enum.IsDefined(Role) || Role == SquadRole.Automatic)
            throw new ArgumentException("Horde squad command payload is invalid.");
    }
}
