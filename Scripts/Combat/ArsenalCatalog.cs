using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;
using Sinerys.Vision.Modes.Horde;

namespace ConquerOfDarkness;

public enum ArsenalCategory
{
    Weapon,
    Gadget,
    Consumable,
    ArsArmor
}

public sealed record ArsenalItem(
    string Id,
    string Name,
    ArsenalCategory Category,
    float Damage = 0.0f,
    float Range = 0.0f,
    string DeploymentId = "");

public sealed record OperatorArsenalLoadout(
    string OperatorId,
    IReadOnlyList<string> Weapons,
    IReadOnlyList<string> Gadgets,
    IReadOnlyList<string> Consumables,
    IReadOnlyList<string> ArsArmor);

public sealed class ArsenalCatalog
{
    public const int TargetWeaponCount = 12;
    public const int TargetGadgetCount = 10;
    public const int TargetConsumableCount = 10;
    public const int TargetArsArmorCount = 8;
    public const int TargetItemCount =
        TargetWeaponCount + TargetGadgetCount + TargetConsumableCount + TargetArsArmorCount;

    private readonly Dictionary<string, ArsenalItem> _items =
        new(StringComparer.OrdinalIgnoreCase);

    private ArsenalCatalog()
    {
    }

    public int Count => _items.Count;
    public int WeaponCount => CountCategory(ArsenalCategory.Weapon);
    public int GadgetCount => CountCategory(ArsenalCategory.Gadget);
    public int ConsumableCount => CountCategory(ArsenalCategory.Consumable);
    public int ArsArmorCount => CountCategory(ArsenalCategory.ArsArmor);
    public bool IsComplete =>
        WeaponCount == TargetWeaponCount &&
        GadgetCount == TargetGadgetCount &&
        ConsumableCount == TargetConsumableCount &&
        ArsArmorCount == TargetArsArmorCount;
    public int MissingItemCount =>
        Math.Max(0, TargetWeaponCount - WeaponCount) +
        Math.Max(0, TargetGadgetCount - GadgetCount) +
        Math.Max(0, TargetConsumableCount - ConsumableCount) +
        Math.Max(0, TargetArsArmorCount - ArsArmorCount);

    public static ArsenalCatalog Load(
        string weaponsPath = "res://Data/Weapons/weapon_types.json",
        string mitigationItemsPath = "res://Data/Items/mitigation_items_database.json",
        string gadgetsPath = "res://Data/Items/arsenal_gadgets_database.json")
    {
        WeaponDocument? weapons = JsonDataLoader.Deserialize<WeaponDocument>(weaponsPath);
        GadgetDocument? gadgets = JsonDataLoader.Deserialize<GadgetDocument>(gadgetsPath);
        if (weapons?.WeaponTypes is not { Count: > 0 } ||
            gadgets?.Version != "1.0.0" ||
            gadgets.Gadgets is null)
        {
            throw new InvalidDataException("Arsenal source catalogs are missing or invalid.");
        }

        MitigationItemCatalog mitigation = MitigationItemCatalog.Load(mitigationItemsPath);
        var catalog = new ArsenalCatalog();
        foreach (WeaponArsenalData? weapon in weapons.WeaponTypes)
        {
            if (weapon is null || string.IsNullOrWhiteSpace(weapon.Id) ||
                string.IsNullOrWhiteSpace(weapon.Name) ||
                !float.IsFinite(weapon.Damage) || weapon.Damage < 0.0f ||
                !float.IsFinite(weapon.Range) || weapon.Range < 0.0f)
            {
                throw new InvalidDataException("Arsenal weapon entry has invalid identity or stats.");
            }

            catalog.Add(new ArsenalItem(
                weapon.Id,
                weapon.Name,
                ArsenalCategory.Weapon,
                weapon.Damage,
                weapon.Range));
        }

        foreach (ArsenalGadgetData? gadget in gadgets.Gadgets)
        {
            if (gadget is null || string.IsNullOrWhiteSpace(gadget.Id) ||
                string.IsNullOrWhiteSpace(gadget.Name) ||
                gadget.DeploymentId is not (
                    "barricade" or "mine" or "turret" or "euclidean_anchor" or "emp_turret" or
                    "distortion_beacon" or "spectrum_telemetry" or "directional_field" or
                    "sensor_drone" or "stf_resupply_cache"))
            {
                throw new InvalidDataException("Arsenal gadget entry has an unsupported deployment.");
            }

            catalog.Add(new ArsenalItem(
                gadget.Id,
                gadget.Name,
                ArsenalCategory.Gadget,
                DeploymentId: gadget.DeploymentId));
        }

        MitigationItemDocument? mitigationItems =
            JsonDataLoader.Deserialize<MitigationItemDocument>(mitigationItemsPath);
        if (mitigationItems?.Consumables is null || mitigationItems.Equipment is null)
            throw new InvalidDataException("Mitigation catalog has no consumable or equipment lists.");

        foreach (ConsumableItem? item in mitigationItems.Consumables)
        {
            if (item is null || !mitigation.TryGetConsumable(item.ItemId, out _))
                throw new InvalidDataException("Mitigation catalog contains an invalid consumable.");
            catalog.Add(new ArsenalItem(item.ItemId, item.Name, ArsenalCategory.Consumable));
        }

        foreach (EquipmentItem? item in mitigationItems.Equipment)
        {
            if (item is null || !mitigation.TryGetEquipment(item.ItemId, out _))
                throw new InvalidDataException("Mitigation catalog contains invalid equipment.");
            catalog.Add(new ArsenalItem(item.ItemId, item.Name, ArsenalCategory.ArsArmor));
        }

        if (!catalog.IsComplete)
        {
            Godot.GD.PushWarning(
                $"[ArsenalCatalog] Loaded {catalog.Count}/{TargetItemCount} configured arsenal entries " +
                $"(weapons {catalog.WeaponCount}/{TargetWeaponCount}, gadgets {catalog.GadgetCount}/{TargetGadgetCount}, " +
                $"consumables {catalog.ConsumableCount}/{TargetConsumableCount}, ARS {catalog.ArsArmorCount}/{TargetArsArmorCount}); " +
                "missing item definitions were not fabricated.");
        }

        return catalog;
    }

    public bool TryGet(string itemId, out ArsenalItem? item)
    {
        if (string.IsNullOrWhiteSpace(itemId))
            throw new ArgumentException("Arsenal item id cannot be empty.", nameof(itemId));
        return _items.TryGetValue(itemId, out item);
    }

    public IReadOnlyList<OperatorArsenalLoadout> BuildEcoOneLoadout(
        IReadOnlyList<string> operatorIds,
        IReadOnlyDictionary<string, IReadOnlyList<string>> assignments)
    {
        ArgumentNullException.ThrowIfNull(operatorIds);
        ArgumentNullException.ThrowIfNull(assignments);
        if (operatorIds.Count != 4)
            throw new ArgumentException("Eco 1 loadout requires exactly four operators.", nameof(operatorIds));

        var uniqueOperators = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var loadouts = new List<OperatorArsenalLoadout>(4);
        foreach (string operatorId in operatorIds)
        {
            if (string.IsNullOrWhiteSpace(operatorId) || !uniqueOperators.Add(operatorId))
                throw new ArgumentException("Eco 1 operator ids must be non-empty and unique.", nameof(operatorIds));
            if (!assignments.TryGetValue(operatorId, out IReadOnlyList<string>? assignedItems))
                throw new KeyNotFoundException($"No arsenal assignment exists for operator '{operatorId}'.");

            var weapons = new List<string>();
            var gadgets = new List<string>();
            var consumables = new List<string>();
            var armor = new List<string>();
            foreach (string itemId in assignedItems)
            {
                if (!TryGet(itemId, out ArsenalItem? item) || item is null)
                    throw new KeyNotFoundException($"Unknown arsenal item '{itemId}'.");

                List<string> bucket = item.Category switch
                {
                    ArsenalCategory.Weapon => weapons,
                    ArsenalCategory.Gadget => gadgets,
                    ArsenalCategory.Consumable => consumables,
                    ArsenalCategory.ArsArmor => armor,
                    _ => throw new ArgumentOutOfRangeException(nameof(item.Category))
                };
                if (!bucket.Contains(item.Id, StringComparer.OrdinalIgnoreCase))
                    bucket.Add(item.Id);
            }

            if (weapons.Count > 2 || gadgets.Count > 2 || consumables.Count > 4 || armor.Count > 1)
                throw new InvalidDataException($"Operator '{operatorId}' exceeds an Eco 1 loadout slot limit.");

            loadouts.Add(new OperatorArsenalLoadout(
                operatorId,
                weapons,
                gadgets,
                consumables,
                armor));
        }

        return loadouts;
    }

    public bool TryDeployGadget(string gadgetId, HordeModeController horde, Godot.Vector3 position)
    {
        ArgumentNullException.ThrowIfNull(horde);
        if (!TryGet(gadgetId, out ArsenalItem? item) ||
            item is not { Category: ArsenalCategory.Gadget })
        {
            throw new KeyNotFoundException($"Unknown deployable gadget '{gadgetId}'.");
        }

        return horde.DeployDefense(item.DeploymentId, position);
    }

    private void Add(ArsenalItem item)
    {
        if (!_items.TryAdd(item.Id, item))
            throw new InvalidDataException($"Duplicate arsenal item id '{item.Id}'.");
    }

    private int CountCategory(ArsenalCategory category)
    {
        int count = 0;
        foreach (ArsenalItem item in _items.Values)
        {
            if (item.Category == category)
                count++;
        }
        return count;
    }

    private sealed class WeaponDocument
    {
        [JsonPropertyName("weaponTypes")]
        public List<WeaponArsenalData>? WeaponTypes { get; set; }
    }

    private sealed class WeaponArsenalData
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("damage")]
        public float Damage { get; set; }

        [JsonPropertyName("range")]
        public float Range { get; set; }
    }

    private sealed class GadgetDocument
    {
        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("gadgets")]
        public List<ArsenalGadgetData>? Gadgets { get; set; }
    }

    private sealed class ArsenalGadgetData
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        [JsonPropertyName("deployment_id")]
        public string DeploymentId { get; set; } = string.Empty;
    }

    private sealed class MitigationItemDocument
    {
        [JsonPropertyName("consumables")]
        public List<ConsumableItem>? Consumables { get; set; }

        [JsonPropertyName("equipment")]
        public List<EquipmentItem>? Equipment { get; set; }
    }
}
