using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum CampaignBridgeStage
{
    ShelterState,
    CraftingInventory,
    FactionTrust,
    WorldConsequence
}

public sealed class CampaignBridgePayload
{
    public CampaignBridgeStage Stage { get; set; }
    public string MissionId { get; set; } = string.Empty;
    public Godot.Collections.Dictionary Data { get; set; } = new();
    public DateTimeOffset TimestampUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class CampaignJsonBridge
{
    private readonly Dictionary<CampaignBridgeStage, Godot.Collections.Dictionary> _bridges;

    public CampaignJsonBridge()
    {
        _bridges = new Dictionary<CampaignBridgeStage, Godot.Collections.Dictionary>
        {
            [CampaignBridgeStage.ShelterState] = new(),
            [CampaignBridgeStage.CraftingInventory] = new(),
            [CampaignBridgeStage.FactionTrust] = new(),
            [CampaignBridgeStage.WorldConsequence] = new()
        };
    }

    public IReadOnlyDictionary<CampaignBridgeStage, Godot.Collections.Dictionary> Bridges => _bridges;

    public void RegisterBridge(CampaignBridgeStage stage, Godot.Collections.Dictionary payload)
    {
        _bridges[stage] = payload ?? new Godot.Collections.Dictionary();
    }

    public CampaignBridgePayload BuildPayload(CampaignBridgeStage stage, string missionId)
    {
        return new CampaignBridgePayload
        {
            Stage = stage,
            MissionId = missionId,
            Data = _bridges.TryGetValue(stage, out Godot.Collections.Dictionary? data) ? data : new Godot.Collections.Dictionary(),
            TimestampUtc = DateTimeOffset.UtcNow
        };
    }

    public string SerializeBridge(CampaignBridgeStage stage)
    {
        if (!_bridges.TryGetValue(stage, out Godot.Collections.Dictionary? data))
        {
            return "{}";
        }

        return Json.Stringify(data);
    }

    public bool UnmarshalBridge(CampaignBridgeStage stage, string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        Variant parsed = Json.ParseString(json);
        if (parsed.VariantType != Variant.Type.Dictionary)
        {
            return false;
        }

        Godot.Collections.Dictionary bridge = parsed.AsGodotDictionary();
        if (!bridge.ContainsKey("schema_version") || !bridge.ContainsKey("bridge_name"))
        {
            return false;
        }

        _bridges[stage] = bridge;
        return true;
    }
}

public sealed class NGPlusShopUpgrade
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Cost { get; set; }
    public int Rank { get; set; }
    public bool Enabled { get; set; }
}

public sealed class NGPlusShop
{
    private readonly Dictionary<string, NGPlusShopUpgrade> _upgrades;
    private readonly Dictionary<string, int> _progress;

    public NGPlusShop()
    {
        _upgrades = new Dictionary<string, NGPlusShopUpgrade>(StringComparer.OrdinalIgnoreCase)
        {
            ["difficulty_scaling"] = new NGPlusShopUpgrade { Id = "difficulty_scaling", Name = "Higher difficulty scaling", Cost = 40, Rank = 1, Enabled = true },
            ["heavy_ammo"] = new NGPlusShopUpgrade { Id = "heavy_ammo", Name = "Heavy ammo reserve", Cost = 55, Rank = 2, Enabled = false },
            ["shelter_mods"] = new NGPlusShopUpgrade { Id = "shelter_mods", Name = "Shelter reinforcement", Cost = 65, Rank = 3, Enabled = false }
        };

        _progress = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyDictionary<string, NGPlusShopUpgrade> Upgrades => _upgrades;
    public IReadOnlyDictionary<string, int> Progress => _progress;

    public bool PurchaseUpgrade(string upgradeId, int points)
    {
        if (string.IsNullOrWhiteSpace(upgradeId) || !_upgrades.TryGetValue(upgradeId, out NGPlusShopUpgrade? upgrade))
        {
            return false;
        }

        if (upgrade.Cost > points)
        {
            return false;
        }

        _progress[upgradeId] = Math.Clamp(_progress.GetValueOrDefault(upgradeId, 0) + 1, 0, 5);
        upgrade.Enabled = true;
        return true;
    }
}
