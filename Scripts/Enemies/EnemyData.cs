using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ConquerOfDarkness;

[Serializable]
public sealed class EnemyData
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("health")]
    public int Health { get; set; } = 100;

    [JsonPropertyName("hp")]
    public int? TemplateHitPoints { get; set; }

    [JsonPropertyName("damage")]
    public int Damage { get; set; } = 10;

    [JsonPropertyName("speed")]
    public float Speed { get; set; } = 5.0f;

    [JsonPropertyName("movementProfile")]
    public string MovementProfile { get; set; } = string.Empty;

    [JsonPropertyName("role")]
    public string Role { get; set; } = "melee";

    [JsonPropertyName("behavior")]
    public string Behavior { get; set; } = "default";

    [JsonPropertyName("bossMechanic")]
    public string BossMechanic { get; set; } = string.Empty;

    [JsonPropertyName("weakness")]
    public string Weakness { get; set; } = string.Empty;

    [JsonPropertyName("wp")]
    public string WeakPoint { get; set; } = string.Empty;

    [JsonPropertyName("blood")]
    public string Blood { get; set; } = string.Empty;

    [JsonPropertyName("spawn")]
    public string Spawn { get; set; } = string.Empty;

    [JsonPropertyName("loot")]
    public string[] Loot { get; set; } = Array.Empty<string>();

    [JsonIgnore]
    public string CatalogCategory { get; set; } = string.Empty;

    [JsonPropertyName("biomes")]
    public string[] Biomes { get; set; } = Array.Empty<string>();

    [JsonPropertyName("ik")]
    public IKSettings? IK { get; set; }

    [JsonPropertyName("drops")]
    public EnemyDrops Drops { get; set; } = new();

    [JsonPropertyName("skinPalette")]
    public string SkinPalette { get; set; } = "default";

    [JsonPropertyName("modelPath")]
    public string ModelPath { get; set; } = "res://Scenes/Enemies/Enemy.tscn";

    [JsonPropertyName("attack")]
    public string Attack { get; set; } = string.Empty;

    [JsonPropertyName("packSize")]
    public int PackSize { get; set; } = 1;

    [JsonPropertyName("attackIntervalSeconds")]
    public float AttackIntervalSeconds { get; set; } = 1.0f;

    [JsonPropertyName("minAttackIntervalSeconds")]
    public float MinAttackIntervalSeconds { get; set; } = 20.0f;

    [JsonPropertyName("maxAttackIntervalSeconds")]
    public float MaxAttackIntervalSeconds { get; set; } = 40.0f;

    [JsonPropertyName("burstCount")]
    public int BurstCount { get; set; } = 1;

    [JsonPropertyName("burstIntervalSeconds")]
    public float BurstIntervalSeconds { get; set; } = 0.08f;
}

[Serializable]
public sealed class IKSettings
{
    [JsonPropertyName("chain")]
    public string ChainType { get; set; } = "tail";

    [JsonPropertyName("chainCount")]
    public int ChainCount { get; set; } = 1;

    [JsonPropertyName("segments")]
    public int Segments { get; set; }

    [JsonIgnore]
    public bool Enabled => Segments > 0;

    [JsonPropertyName("segmentLength")]
    public float SegmentLength { get; set; } = 0.5f;
}

[Serializable]
public sealed class EnemyDrops
{
    [JsonPropertyName("items")]
    public string[] Items { get; set; } = Array.Empty<string>();

    [JsonPropertyName("scrap")]
    public int Scrap { get; set; }

    [JsonPropertyName("xp")]
    public int Xp { get; set; }
}

[Serializable]
public sealed class BossCatalogDocument
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; }

    [JsonPropertyName("bossTypes")]
    public List<BossDefinition> BossTypes { get; set; } = new();
}

[Serializable]
public sealed class BossDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("health")]
    public int Health { get; set; }

    [JsonPropertyName("damage")]
    public int Damage { get; set; }

    [JsonPropertyName("speed")]
    public float Speed { get; set; }

    [JsonPropertyName("movementProfile")]
    public string MovementProfile { get; set; } = string.Empty;

    [JsonPropertyName("behavior")]
    public string Behavior { get; set; } = string.Empty;

    [JsonPropertyName("weakness")]
    public string Weakness { get; set; } = string.Empty;

    [JsonPropertyName("weakPoint")]
    public string WeakPoint { get; set; } = string.Empty;

    [JsonPropertyName("color")]
    public string ColorHex { get; set; } = string.Empty;

    [JsonPropertyName("arena")]
    public string Arena { get; set; } = string.Empty;

    [JsonPropertyName("mechanic")]
    public string Mechanic { get; set; } = string.Empty;

    [JsonPropertyName("mechanicDescription")]
    public string MechanicDescription { get; set; } = string.Empty;

    [JsonPropertyName("minionTypes")]
    public string[] MinionTypes { get; set; } = Array.Empty<string>();

    [JsonPropertyName("phases")]
    public string[] Phases { get; set; } = Array.Empty<string>();

    [JsonPropertyName("referenceImage")]
    public string ReferenceImage { get; set; } = string.Empty;

    [JsonPropertyName("modelPath")]
    public string ModelPath { get; set; } = "res://Scenes/Enemies/Enemy.tscn";
}
