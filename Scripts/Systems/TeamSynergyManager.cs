using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public sealed class TeamSynergyManager
{
    private readonly Dictionary<string, int> _weaponMastery;

    public TeamSynergyManager()
    {
        _weaponMastery = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["rifle"] = 0,
            ["smg"] = 0,
            ["shotgun"] = 0,
            ["heavy"] = 0
        };
    }

    public IReadOnlyDictionary<string, int> WeaponMastery => _weaponMastery;

    public void RegisterWeaponUsage(string weaponId, int progress = 1)
    {
        if (string.IsNullOrWhiteSpace(weaponId) || progress <= 0)
        {
            return;
        }

        if (!_weaponMastery.ContainsKey(weaponId))
        {
            _weaponMastery[weaponId] = 0;
        }

        _weaponMastery[weaponId] = Mathf.Clamp(_weaponMastery[weaponId] + progress, 0, 5);
    }

    public int GetMasteryLevel(string weaponId)
    {
        if (string.IsNullOrWhiteSpace(weaponId))
        {
            return 0;
        }

        return _weaponMastery.TryGetValue(weaponId, out int level) ? level : 0;
    }

    public float GetSquadBuffMultiplier()
    {
        int total = 0;
        foreach (int value in _weaponMastery.Values)
        {
            total += value;
        }

        return 1.0f + (total / 10.0f);
    }

    public Dictionary<string, float> GetSquadBuffs()
    {
        Dictionary<string, float> buffs = new(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, int> mastery in _weaponMastery)
        {
            float multiplier = 1.0f + (mastery.Value * 0.08f);
            buffs[mastery.Key] = multiplier;
        }

        return buffs;
    }

    public bool TriggerOverclockForWeapon(string weaponId, int threshold = 3)
    {
        if (string.IsNullOrWhiteSpace(weaponId))
        {
            return false;
        }

        int level = GetMasteryLevel(weaponId);
        return level >= threshold;
    }
}
