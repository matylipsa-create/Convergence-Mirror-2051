using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;

namespace Sinerys.Vision.Progression;

public sealed class MutagenCatalog
{
    private const string BaseDataPath = "res://Data/Progression/mutagens_base.json";
    private const string SubDataPath = "res://Data/Progression/sub_mutagens.json";
    private const string StoneDataPath = "res://Data/Progression/amplifier_stones.json";
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly Dictionary<string, MutagenDefinition> _mutagens;
    private readonly List<MutagenDefinition> _orderedMutagens;
    private readonly Dictionary<string, SubMutagenDefinition> _subMutagens;
    private readonly Dictionary<string, AmplifierStoneDefinition> _stones;

    private MutagenCatalog(
        List<MutagenDefinition> orderedMutagens,
        Dictionary<string, MutagenDefinition> mutagens,
        Dictionary<string, SubMutagenDefinition> subMutagens,
        Dictionary<string, AmplifierStoneDefinition> stones)
    {
        _orderedMutagens = orderedMutagens;
        _mutagens = mutagens;
        _subMutagens = subMutagens;
        _stones = stones;
    }

    public IReadOnlyList<MutagenDefinition> Mutagens => _orderedMutagens;
    public IReadOnlyCollection<SubMutagenDefinition> SubMutagens => _subMutagens.Values;
    public IReadOnlyCollection<AmplifierStoneDefinition> Stones => _stones.Values;

    public static MutagenCatalog LoadDefault()
    {
        List<MutagenDefinition> mutagens =
            Deserialize<MutagenDefinition>(BaseDataPath, "mutagens");
        List<SubMutagenDefinition> subMutagens =
            Deserialize<SubMutagenDefinition>(SubDataPath, "subMutagens");
        List<AmplifierStoneDefinition> stones =
            Deserialize<AmplifierStoneDefinition>(StoneDataPath, "amplifierStones");

        if (mutagens.Count != 5 || subMutagens.Count != 20 || stones.Count != 5)
        {
            throw new InvalidDataException(
                "Mutagen data must define 5 base mutagens, 20 sub-mutagens, and 5 amplifier stones.");
        }

        var mutagenMap = new Dictionary<string, MutagenDefinition>(StringComparer.Ordinal);
        foreach (MutagenDefinition mutagen in mutagens)
        {
            ValidateMutagen(mutagen);
            if (!mutagenMap.TryAdd(mutagen.Id, mutagen))
                throw new InvalidDataException($"Duplicate mutagen id '{mutagen.Id}'.");
        }

        var subMap = new Dictionary<string, SubMutagenDefinition>(StringComparer.Ordinal);
        foreach (SubMutagenDefinition subMutagen in subMutagens)
        {
            if (string.IsNullOrWhiteSpace(subMutagen.Id) ||
                string.IsNullOrWhiteSpace(subMutagen.ParentBase) ||
                string.IsNullOrWhiteSpace(subMutagen.Name) ||
                string.IsNullOrWhiteSpace(subMutagen.Description) ||
                !mutagenMap.ContainsKey(subMutagen.ParentBase) ||
                !subMap.TryAdd(subMutagen.Id, subMutagen))
            {
                throw new InvalidDataException($"Invalid or duplicate sub-mutagen '{subMutagen.Id}'.");
            }
        }

        foreach (SubMutagenDefinition subMutagen in subMutagens)
        {
            foreach (KeyValuePair<string, float> modifier in subMutagen.Modifiers)
            {
                if (string.IsNullOrWhiteSpace(modifier.Key) || !float.IsFinite(modifier.Value))
                {
                    throw new InvalidDataException(
                        $"Sub-mutagen '{subMutagen.Id}' has an invalid modifier.");
                }
            }
        }

        foreach (MutagenDefinition mutagen in mutagens)
        {
            if (mutagen.AllowedSubMutagens.Count != 4)
                throw new InvalidDataException($"Mutagen '{mutagen.Id}' must allow exactly four sub-mutagens.");

            foreach (string subMutagenId in mutagen.AllowedSubMutagens)
            {
                if (!subMap.TryGetValue(subMutagenId, out SubMutagenDefinition? subMutagen) ||
                    subMutagen.ParentBase != mutagen.Id)
                {
                    throw new InvalidDataException(
                        $"Mutagen '{mutagen.Id}' has an invalid sub-mutagen reference '{subMutagenId}'.");
                }
            }
        }

        var stoneMap = new Dictionary<string, AmplifierStoneDefinition>(StringComparer.Ordinal);
        var stoneTargets = new HashSet<string>(StringComparer.Ordinal);
        foreach (AmplifierStoneDefinition stone in stones)
        {
            if (string.IsNullOrWhiteSpace(stone.Id) ||
                !mutagenMap.ContainsKey(stone.MutagenId) ||
                stone.Tier is < 1 or > 5 ||
                !float.IsFinite(stone.DropChance) || stone.DropChance is < 0.0f or > 1.0f ||
                !stoneMap.TryAdd(stone.Id, stone))
            {
                throw new InvalidDataException($"Invalid or duplicate amplifier stone '{stone.Id}'.");
            }

            if (!stoneTargets.Add(stone.MutagenId))
                throw new InvalidDataException(
                    $"More than one base amplifier stone targets '{stone.MutagenId}'.");
        }

        if (stoneTargets.Count != mutagenMap.Count)
            throw new InvalidDataException("Every base mutagen must have one amplifier stone definition.");

        return new MutagenCatalog(mutagens, mutagenMap, subMap, stoneMap);
    }

    public bool TryGetMutagen(string id, out MutagenDefinition mutagen) =>
        _mutagens.TryGetValue(id, out mutagen!);

    public bool TryGetSubMutagen(string id, out SubMutagenDefinition subMutagen) =>
        _subMutagens.TryGetValue(id, out subMutagen!);

    public bool TryGetStone(string id, out AmplifierStoneDefinition stone) =>
        _stones.TryGetValue(id, out stone!);

    private static List<T> Deserialize<T>(string path, string propertyName)
    {
        if (!Godot.FileAccess.FileExists(path))
            throw new FileNotFoundException($"Mutagen data file was not found: '{path}'.");

        using JsonDocument document = JsonDocument.Parse(Godot.FileAccess.GetFileAsString(path));
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("schemaVersion", out JsonElement version) ||
            !version.TryGetInt32(out int schemaVersion) || schemaVersion != 1 ||
            !root.TryGetProperty(propertyName, out JsonElement entries))
        {
            throw new InvalidDataException($"Mutagen data file '{path}' has an unsupported schema.");
        }

        return JsonSerializer.Deserialize<List<T>>(entries.GetRawText(), SerializerOptions)
            ?? throw new InvalidDataException($"Mutagen data file '{path}' is empty.");
    }

    private static void ValidateMutagen(MutagenDefinition mutagen)
    {
        if (string.IsNullOrWhiteSpace(mutagen.Id) ||
            string.IsNullOrWhiteSpace(mutagen.Name) ||
            string.IsNullOrWhiteSpace(mutagen.Description) ||
            string.IsNullOrWhiteSpace(mutagen.Inspiration) ||
            !float.IsFinite(mutagen.EveCost) || mutagen.EveCost < 0.0f ||
            !float.IsFinite(mutagen.Cooldown) || mutagen.Cooldown < 0.0f ||
            mutagen.Levels.Count != 5 ||
            string.IsNullOrWhiteSpace(mutagen.BaseEffect.Type) ||
            !float.IsFinite(mutagen.BaseEffect.Duration) || mutagen.BaseEffect.Duration <= 0.0f)
        {
            throw new InvalidDataException($"Mutagen '{mutagen.Id}' has invalid metadata or effect values.");
        }

        int previousXp = -1;
        for (int index = 0; index < mutagen.Levels.Count; index++)
        {
            MutagenLevelDefinition level = mutagen.Levels[index];
            if (level.Level != index + 1 || level.XpRequired < 0 ||
                level.XpRequired < previousXp || !float.IsFinite(level.Duration) ||
                level.Duration <= 0.0f)
            {
                throw new InvalidDataException(
                    $"Mutagen '{mutagen.Id}' must define valid, ordered mastery levels 1-5.");
            }

            previousXp = level.XpRequired;
        }
    }
}

public sealed class MutagenDefinition
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("description")] public string Description { get; set; } = string.Empty;
    [JsonPropertyName("inspiration")] public string Inspiration { get; set; } = string.Empty;
    [JsonPropertyName("eveCost")] public float EveCost { get; set; }
    [JsonPropertyName("cooldown")] public float Cooldown { get; set; }
    [JsonPropertyName("baseEffect")] public MutagenEffectDefinition BaseEffect { get; set; } = new();
    [JsonPropertyName("levels")] public List<MutagenLevelDefinition> Levels { get; set; } = new();
    [JsonPropertyName("allowedSubMutagens")] public List<string> AllowedSubMutagens { get; set; } = new();
}

public sealed class MutagenEffectDefinition
{
    [JsonPropertyName("type")] public string Type { get; set; } = string.Empty;
    [JsonPropertyName("hpPerSecond")] public float HpPerSecond { get; set; }
    [JsonPropertyName("damageMultiplier")] public float DamageMultiplier { get; set; } = 1.0f;
    [JsonPropertyName("speedMultiplier")] public float SpeedMultiplier { get; set; } = 1.0f;
    [JsonPropertyName("seeInvisible")] public bool SeeInvisible { get; set; }
    [JsonPropertyName("markEnemies")] public bool MarkEnemies { get; set; }
    [JsonPropertyName("radius")] public float Radius { get; set; }
    [JsonPropertyName("damage")] public float Damage { get; set; }
    [JsonPropertyName("duration")] public float Duration { get; set; }
}

public sealed class MutagenLevelDefinition
{
    [JsonPropertyName("level")] public int Level { get; set; }
    [JsonPropertyName("xpRequired")] public int XpRequired { get; set; }
    [JsonPropertyName("hpPerSecond")] public float HpPerSecond { get; set; }
    [JsonPropertyName("damageMultiplier")] public float DamageMultiplier { get; set; } = 1.0f;
    [JsonPropertyName("speedMultiplier")] public float SpeedMultiplier { get; set; } = 1.0f;
    [JsonPropertyName("seeInvisible")] public bool SeeInvisible { get; set; }
    [JsonPropertyName("markEnemies")] public bool MarkEnemies { get; set; }
    [JsonPropertyName("radius")] public float Radius { get; set; }
    [JsonPropertyName("damage")] public float Damage { get; set; }
    [JsonPropertyName("duration")] public float Duration { get; set; }
}

public sealed class SubMutagenDefinition
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("parentBase")] public string ParentBase { get; set; } = string.Empty;
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("description")] public string Description { get; set; } = string.Empty;
    [JsonPropertyName("modifiers")] public Dictionary<string, float> Modifiers { get; set; } = new();
}

public sealed class AmplifierStoneDefinition
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;
    [JsonPropertyName("mutagenId")] public string MutagenId { get; set; } = string.Empty;
    [JsonPropertyName("tier")] public int Tier { get; set; }
    [JsonPropertyName("dropChance")] public float DropChance { get; set; }
}
