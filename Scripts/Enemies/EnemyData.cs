using System;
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
