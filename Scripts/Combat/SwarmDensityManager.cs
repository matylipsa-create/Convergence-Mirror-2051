using System;
using ConquerOfDarkness.Data.DTOs;
using Godot;

namespace ConquerOfDarkness;

public enum EnemyCategory
{
    Horde,
    Elite,
    Boss
}

[GlobalClass]
public partial class SwarmDensityManager : Node
{
    private EnemyCategory? _lastBlockedCategory;

    [Export(PropertyHint.Range, "40,300,1")]
    public int MaxScreenUnits { get; set; } = 300;

    [Export(PropertyHint.Range, "40,60,1")]
    public int MinimumNearbyHordeUnits { get; set; } = 40;

    [Export(PropertyHint.Range, "40,60,1")]
    public int MaximumNearbyHordeUnits { get; set; } = 60;

    [Export(PropertyHint.Range, "1,3,1")]
    public int MaximumElites { get; private set; } = 3;

    [Export(PropertyHint.Range, "1,1,1")]
    public int MaximumBosses { get; private set; } = 1;

    public int ActiveHordeCount { get; private set; }
    public int ActiveNearbyHordeCount { get; private set; }
    public int ActiveElitesCount { get; private set; }
    public int ActiveBossCount { get; private set; }
    public int ActiveScreenUnitCount =>
        ActiveHordeCount + ActiveElitesCount + ActiveBossCount;

    public void SetRecommendedNearbyHordeUnits(int unitCount)
    {
        if (unitCount is < 40 or > 60)
            throw new ArgumentOutOfRangeException(nameof(unitCount));
        MaximumNearbyHordeUnits = unitCount;
    }

    public void Configure(BreachDirectorRulesDto rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        MaxScreenUnits = rules.MaximumScreenUnits;
        MinimumNearbyHordeUnits = rules.MinimumNearbyHordeUnits;
        MaximumNearbyHordeUnits = rules.MaximumNearbyHordeUnits;
        MaximumElites = rules.MaximumElites;
        MaximumBosses = rules.MaximumBosses;
    }

    public override void _Ready()
    {
        if (MaxScreenUnits < 40 ||
            MinimumNearbyHordeUnits is < 40 or > 60 ||
            MaximumNearbyHordeUnits is < 40 or > 60 ||
            MinimumNearbyHordeUnits > MaximumNearbyHordeUnits ||
            MaximumElites != 3 ||
            MaximumBosses != 1)
        {
            throw new InvalidOperationException($"{nameof(SwarmDensityManager)} has invalid spawn limits.");
        }
    }

    public bool CanSpawnEnemy(EnemyCategory category)
        => CanSpawnEnemy(category, isNearby: true);

    public bool CanSpawnEnemy(EnemyCategory category, bool isNearby)
    {
        bool allowed = category switch
        {
            EnemyCategory.Horde =>
                ActiveScreenUnitCount < MaxScreenUnits &&
                (!isNearby || ActiveNearbyHordeCount < MaximumNearbyHordeUnits),
            EnemyCategory.Elite =>
                ActiveScreenUnitCount < MaxScreenUnits &&
                ActiveElitesCount < MaximumElites,
            EnemyCategory.Boss =>
                ActiveScreenUnitCount < MaxScreenUnits &&
                ActiveBossCount < MaximumBosses,
            _ => throw new ArgumentOutOfRangeException(nameof(category))
        };

        if (!allowed)
        {
            if (_lastBlockedCategory != category)
            {
                GD.Print(
                    $"[SwarmDensityManager] Spawn held ({category}): " +
                    $"{ActiveHordeCount} horde, {ActiveElitesCount} elite, {ActiveBossCount} boss, " +
                    $"{ActiveScreenUnitCount}/{MaxScreenUnits} screen units.");
                _lastBlockedCategory = category;
            }
        }
        return allowed;
    }

    public void RegisterSpawn(EnemyCategory category)
        => RegisterSpawn(category, isNearby: true);

    public void RegisterSpawn(EnemyCategory category, bool isNearby)
    {
        if (!CanSpawnEnemy(category, isNearby))
            throw new InvalidOperationException($"Cannot register {category} enemy: spawn limit reached.");

        AdjustCount(category, 1);
        if (category == EnemyCategory.Horde && isNearby)
            ActiveNearbyHordeCount++;
        _lastBlockedCategory = null;
        if (category != EnemyCategory.Horde || ActiveHordeCount % 10 == 0 || ActiveHordeCount == 1)
        {
            GD.Print(
                $"[SwarmDensityManager] Spawned {category}: " +
                $"{ActiveHordeCount} horde, {ActiveElitesCount} elite, {ActiveBossCount} boss.");
        }
    }

    public void UnregisterSpawn(EnemyCategory category)
        => UnregisterSpawn(category, isNearby: true);

    public void UnregisterSpawn(EnemyCategory category, bool isNearby)
    {
        int currentCount = GetCount(category);
        if (currentCount <= 0)
            throw new InvalidOperationException($"Cannot unregister {category}: no active unit is tracked.");
        if (category == EnemyCategory.Horde && isNearby && ActiveNearbyHordeCount <= 0)
            throw new InvalidOperationException("Cannot unregister a nearby horde unit: no nearby unit is tracked.");

        AdjustCount(category, -1);
        if (category == EnemyCategory.Horde && isNearby)
            ActiveNearbyHordeCount--;
    }

    public void UpdateHordeProximity(bool wasNearby, bool isNearby)
    {
        if (wasNearby == isNearby)
            return;
        if (wasNearby && ActiveNearbyHordeCount <= 0)
            throw new InvalidOperationException("Nearby horde tracking would become negative.");

        ActiveNearbyHordeCount += isNearby ? 1 : -1;
    }

    private int GetCount(EnemyCategory category) => category switch
    {
        EnemyCategory.Horde => ActiveHordeCount,
        EnemyCategory.Elite => ActiveElitesCount,
        EnemyCategory.Boss => ActiveBossCount,
        _ => throw new ArgumentOutOfRangeException(nameof(category))
    };

    private void AdjustCount(EnemyCategory category, int amount)
    {
        switch (category)
        {
            case EnemyCategory.Horde:
                ActiveHordeCount += amount;
                break;
            case EnemyCategory.Elite:
                ActiveElitesCount += amount;
                break;
            case EnemyCategory.Boss:
                ActiveBossCount += amount;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(category));
        }
    }
}
