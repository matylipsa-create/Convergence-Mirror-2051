using System;
using System.Collections.Generic;

namespace Sinerys.Vision.Core.Payloads;

public sealed class HordeProgressPayload
{
    public int SchemaVersion { get; set; } = 1;
    public int HighestWave { get; set; }
    public int CurrentWave { get; set; }
    public int SquadSize { get; set; } = 4;
    public List<int> DefeatedLeaderWaves { get; set; } = new();
    public List<int> DefeatedBossMilestones { get; set; } = new();
    public List<string> PermanentRewards { get; set; } = new();

    public void Validate()
    {
        if (SchemaVersion != 1)
            throw new ArgumentOutOfRangeException(nameof(SchemaVersion));
        if (HighestWave is < 0 or > 1000 ||
            CurrentWave is < 0 or > 1000 ||
            SquadSize is < 1 or > 16)
            throw new ArgumentOutOfRangeException(nameof(HighestWave));

        ValidateWaveList(DefeatedLeaderWaves, requireMilestone: false);
        ValidateWaveList(DefeatedBossMilestones, requireMilestone: true);
        if (PermanentRewards is null)
            throw new ArgumentException("Permanent rewards cannot be null.", nameof(PermanentRewards));
        var uniqueRewards = new HashSet<string>(StringComparer.Ordinal);
        foreach (string reward in PermanentRewards)
        {
            if (string.IsNullOrWhiteSpace(reward) || !uniqueRewards.Add(reward))
                throw new ArgumentException("Permanent reward identifiers must be unique and non-empty.");
        }
    }

    private static void ValidateWaveList(List<int> waves, bool requireMilestone)
    {
        if (waves is null)
            throw new ArgumentException("Wave reward list cannot be null.", nameof(waves));

        int previous = 0;
        foreach (int wave in waves)
        {
            if (wave <= previous || wave > 1000 || (requireMilestone && wave % 100 != 0))
                throw new ArgumentException("Reward waves must be unique, sorted, and within 1..1000.");
            previous = wave;
        }
    }
}
