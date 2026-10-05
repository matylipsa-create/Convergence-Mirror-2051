using System;
using System.Collections;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum InBattleRecipe
{
    EmergencyBandage,
    IncendiaryAmmoModifier
}

public sealed class InBattleCrafting
{
    private readonly Dictionary<string, int> _inventory;
    private readonly Dictionary<InBattleRecipe, int> _craftedThisMission;

    public InBattleCrafting()
    {
        _inventory = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["cloth_rolls"] = 6,
            ["metal_scrap"] = 6,
            ["chemical_agents"] = 4,
            ["bandages"] = 0,
            ["incendiary_ammo_mods"] = 0
        };

        _craftedThisMission = new Dictionary<InBattleRecipe, int>
        {
            [InBattleRecipe.EmergencyBandage] = 0,
            [InBattleRecipe.IncendiaryAmmoModifier] = 0
        };
    }

    public IReadOnlyDictionary<string, int> Inventory => _inventory;
    public IReadOnlyDictionary<InBattleRecipe, int> CraftedThisMission => _craftedThisMission;

    public bool CanCraft(InBattleRecipe recipe, int quantity = 1)
    {
        if (quantity <= 0)
        {
            return false;
        }

        return recipe switch
        {
            InBattleRecipe.EmergencyBandage =>
                _inventory.TryGetValue("cloth_rolls", out int cloth) && cloth >= quantity &&
                _inventory.TryGetValue("metal_scrap", out int metal) && metal >= quantity &&
                _inventory.TryGetValue("chemical_agents", out int chemical) && chemical >= quantity,
            InBattleRecipe.IncendiaryAmmoModifier =>
                _inventory.TryGetValue("cloth_rolls", out int clothMods) && clothMods >= quantity &&
                _inventory.TryGetValue("metal_scrap", out int metalMods) && metalMods >= quantity &&
                _inventory.TryGetValue("chemical_agents", out int chemicalMods) && chemicalMods >= quantity,
            _ => false
        };
    }

    public bool Craft(InBattleRecipe recipe, int quantity = 1)
    {
        if (!CanCraft(recipe, quantity))
        {
            return false;
        }

        if (recipe == InBattleRecipe.EmergencyBandage)
        {
            Consume("cloth_rolls", quantity);
            Consume("metal_scrap", quantity);
            Consume("chemical_agents", quantity);
            Add("bandages", quantity);
            _craftedThisMission[recipe] += quantity;
            return true;
        }

        if (recipe == InBattleRecipe.IncendiaryAmmoModifier)
        {
            Consume("cloth_rolls", quantity);
            Consume("metal_scrap", quantity);
            Consume("chemical_agents", quantity);
            Add("incendiary_ammo_mods", quantity);
            _craftedThisMission[recipe] += quantity;
            return true;
        }

        return false;
    }

    public bool TryCraftEmergencyBandage(int quantity = 1)
    {
        return Craft(InBattleRecipe.EmergencyBandage, quantity);
    }

    public bool TryCraftIncendiaryAmmoModifier(int quantity = 1)
    {
        return Craft(InBattleRecipe.IncendiaryAmmoModifier, quantity);
    }

    public void AddResource(string resourceId, int amount)
    {
        if (string.IsNullOrWhiteSpace(resourceId) || amount == 0)
        {
            return;
        }

        Add(resourceId, amount);
    }

    public void RemoveResource(string resourceId, int amount)
    {
        if (string.IsNullOrWhiteSpace(resourceId) || amount == 0)
        {
            return;
        }

        Consume(resourceId, amount);
    }

    public Godot.Collections.Dictionary ExportState()
    {
        Godot.Collections.Dictionary state = new();
        foreach (KeyValuePair<string, int> item in _inventory)
        {
            state[item.Key] = item.Value;
        }

        state["crafted_bandages"] = _craftedThisMission[InBattleRecipe.EmergencyBandage];
        state["crafted_incendiary_mods"] = _craftedThisMission[InBattleRecipe.IncendiaryAmmoModifier];
        return state;
    }

    public void ApplyState(Godot.Collections.Dictionary state)
    {
        _inventory.Clear();
        _inventory["cloth_rolls"] = 0;
        _inventory["metal_scrap"] = 0;
        _inventory["chemical_agents"] = 0;
        _inventory["bandages"] = 0;
        _inventory["incendiary_ammo_mods"] = 0;

        foreach (KeyValuePair<Variant, Variant> entry in state)
        {
            if (entry.Key.AsString() is string key && entry.Value.VariantType == Variant.Type.Int)
            {
                _inventory[key] = entry.Value.AsInt32();
            }
        }
    }

    private void Add(string key, int amount)
    {
        if (!_inventory.TryGetValue(key, out _))
        {
            _inventory[key] = 0;
        }

        _inventory[key] = Math.Max(0, _inventory[key] + amount);
    }

    private void Consume(string key, int amount)
    {
        if (!_inventory.TryGetValue(key, out _))
        {
            _inventory[key] = 0;
        }

        _inventory[key] = Math.Max(0, _inventory[key] - amount);
    }
}
