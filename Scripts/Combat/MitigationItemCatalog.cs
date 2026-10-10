using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Serialization;

namespace ConquerOfDarkness;

public sealed class MitigationItemCatalog
{
    private readonly Dictionary<string, ConsumableItem> _consumables =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EquipmentItem> _equipment =
        new(StringComparer.OrdinalIgnoreCase);

    private MitigationItemCatalog()
    {
    }

    public int ConsumableCount => _consumables.Count;
    public int EquipmentCount => _equipment.Count;

    public static MitigationItemCatalog Load(
        string path = "res://Data/Items/mitigation_items_database.json")
    {
        MitigationItemDocument? document = JsonDataLoader.Deserialize<MitigationItemDocument>(path);
        if (document is null || document.Version != "1.0.0" ||
            document.Consumables is null || document.Equipment is null)
        {
            throw new InvalidDataException($"Mitigation item catalog '{path}' has invalid metadata.");
        }

        var catalog = new MitigationItemCatalog();
        foreach (ConsumableItem? item in document.Consumables)
        {
            if (item is null)
                throw new InvalidDataException("Mitigation item catalog contains a null consumable.");
            item.Validate();
            if (!catalog._consumables.TryAdd(item.ItemId, item))
                throw new InvalidDataException($"Duplicate consumable id '{item.ItemId}'.");
        }

        foreach (EquipmentItem? item in document.Equipment)
        {
            if (item is null)
                throw new InvalidDataException("Mitigation item catalog contains null equipment.");
            item.Validate();
            if (!catalog._equipment.TryAdd(item.ItemId, item))
                throw new InvalidDataException($"Duplicate equipment id '{item.ItemId}'.");
        }

        foreach (string id in catalog._consumables.Keys)
        {
            if (catalog._equipment.ContainsKey(id))
                throw new InvalidDataException($"Item id '{id}' is duplicated across item categories.");
        }

        return catalog;
    }

    public bool TryGetConsumable(string id, out ConsumableItem? item)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Consumable id cannot be empty.", nameof(id));
        return _consumables.TryGetValue(id, out item);
    }

    public bool TryGetEquipment(string id, out EquipmentItem? item)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Equipment id cannot be empty.", nameof(id));
        return _equipment.TryGetValue(id, out item);
    }

    public EquipmentItem CreateEquipmentRuntimeInstance(string id)
    {
        if (!TryGetEquipment(id, out EquipmentItem? item) || item is null)
            throw new KeyNotFoundException($"Equipment '{id}' is not present in the mitigation catalog.");
        return item.CreateRuntimeInstance();
    }

    private sealed class MitigationItemDocument
    {
        [JsonPropertyName("version")]
        public string Version { get; set; } = string.Empty;

        [JsonPropertyName("consumables")]
        public List<ConsumableItem>? Consumables { get; set; }

        [JsonPropertyName("equipment")]
        public List<EquipmentItem>? Equipment { get; set; }
    }
}
