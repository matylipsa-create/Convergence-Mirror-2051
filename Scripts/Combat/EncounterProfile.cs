using System;

namespace Convergence.Combat;

public enum EncounterMode : byte
{
    Campaign,
    Horde
}

public readonly record struct EncounterProfile(
    EncounterMode Mode,
    int StageCount,
    int WaveCount,
    int BossWave,
    int BossInterval,
    string FixedBossId,
    string SupportBossId,
    bool UsesSharedAi,
    bool UsesClosedCorridors,
    bool UsesStructures,
    bool UsesSharedLootScoring);

public static class EncounterProfiles
{
    public const int CampaignBossCount = 7;
    public const int CampaignWavesPerBoss = 20;
    public const int HordeTotalWaves = 20;
    public const int HordeBossWave = 20;
    public const int HordeBossInterval = 10;
    public const string HordeSupportBossId = "elite_enforcer";
    public const string HordeFinalBossId = "elite_colossus";

    public static EncounterProfile Horde { get; } = new(
        EncounterMode.Horde,
        StageCount: 1,
        WaveCount: HordeTotalWaves,
        BossWave: HordeBossWave,
        BossInterval: HordeBossInterval,
        FixedBossId: HordeFinalBossId,
        SupportBossId: HordeSupportBossId,
        UsesSharedAi: true,
        UsesClosedCorridors: true,
        UsesStructures: true,
        UsesSharedLootScoring: true);

    public static EncounterProfile CampaignMission(string fixedBossId, int waveCount)
    {
        ArgumentNullException.ThrowIfNull(fixedBossId);
        if (waveCount <= 0)
            throw new ArgumentOutOfRangeException(nameof(waveCount));

        return new EncounterProfile(
            EncounterMode.Campaign,
            CampaignBossCount,
            waveCount,
            string.IsNullOrWhiteSpace(fixedBossId) ? 0 : waveCount,
            BossInterval: 3,
            fixedBossId,
            SupportBossId: HordeSupportBossId,
            UsesSharedAi: true,
            UsesClosedCorridors: true,
            UsesStructures: true,
            UsesSharedLootScoring: true);
    }

    public static string BossForWave(in EncounterProfile profile, int wave)
    {
        if (wave < 1 || wave > profile.WaveCount)
            throw new ArgumentOutOfRangeException(nameof(wave));

        if (profile.BossWave == wave)
            return profile.FixedBossId;
        if (profile.BossInterval > 0 && wave % profile.BossInterval == 0)
            return profile.SupportBossId;
        return string.Empty;
    }

    public static bool IsBossWave(in EncounterProfile profile, int wave) =>
        !string.IsNullOrEmpty(BossForWave(profile, wave));
}
