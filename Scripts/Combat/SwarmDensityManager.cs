using System;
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

    public int ActiveHordeCount { get; private set; }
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

    public override void _Ready()
    {
        if (MaxScreenUnits < 40 ||
            MinimumNearbyHordeUnits is < 40 or > 60 ||
            MaximumNearbyHordeUnits is < 40 or > 60 ||
            MinimumNearbyHordeUnits > MaximumNearbyHordeUnits)
        {
            throw new InvalidOperationException($"{nameof(SwarmDensityManager)} has invalid spawn limits.");
        }
    }

    public bool CanSpawnEnemy(EnemyCategory category)
    {
        bool allowed = category switch
        {
            EnemyCategory.Horde =>
                ActiveScreenUnitCount < MaxScreenUnits &&
                ActiveHordeCount < MaximumNearbyHordeUnits,
            EnemyCategory.Elite =>
                ActiveScreenUnitCount < MaxScreenUnits &&
                ActiveElitesCount < 3,
            EnemyCategory.Boss =>
                ActiveScreenUnitCount < MaxScreenUnits &&
                ActiveBossCount < 1,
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
    {
        if (!CanSpawnEnemy(category))
            throw new InvalidOperationException($"Cannot register {category} enemy: spawn limit reached.");

        AdjustCount(category, 1);
        _lastBlockedCategory = null;
        if (category != EnemyCategory.Horde || ActiveHordeCount % 10 == 0 || ActiveHordeCount == 1)
        {
            GD.Print(
                $"[SwarmDensityManager] Spawned {category}: " +
                $"{ActiveHordeCount} horde, {ActiveElitesCount} elite, {ActiveBossCount} boss.");
        }
    }

    public void UnregisterSpawn(EnemyCategory category)
    {
        int currentCount = GetCount(category);
        if (currentCount <= 0)
            throw new InvalidOperationException($"Cannot unregister {category}: no active unit is tracked.");

        AdjustCount(category, -1);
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
