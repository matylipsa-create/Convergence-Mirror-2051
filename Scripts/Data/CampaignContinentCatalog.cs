using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Serialization;

namespace ConquerOfDarkness;

public sealed class CampaignContinentCatalog
{
    private readonly Dictionary<string, ContinentCampaignProfile> _continents;

    private CampaignContinentCatalog(Dictionary<string, ContinentCampaignProfile> continents) =>
        _continents = continents;

    public IReadOnlyCollection<ContinentCampaignProfile> Continents => _continents.Values;

    public static CampaignContinentCatalog Load(
        string path = "res://Data/Campaign/continent_asia_east.json")
    {
        ContinentCampaignProfile? continent = JsonDataLoader.Deserialize<ContinentCampaignProfile>(path);
        if (continent is null)
            throw new InvalidDataException($"Continent file '{path}' is empty.");

        continent.Validate();
        return new CampaignContinentCatalog(
            new Dictionary<string, ContinentCampaignProfile>(StringComparer.OrdinalIgnoreCase)
            {
                [continent.ContinentId] = continent
            });
    }

    public bool TryGet(string continentId, out ContinentCampaignProfile? continent)
    {
        if (string.IsNullOrWhiteSpace(continentId))
            throw new ArgumentException("Continent id cannot be empty.", nameof(continentId));
        return _continents.TryGetValue(continentId, out continent);
    }

    public IReadOnlyList<DynamicSubBreach> GetActiveSubBreaches(
        string continentId,
        DateTimeOffset nowUtc)
    {
        if (!TryGet(continentId, out ContinentCampaignProfile? continent) || continent is null)
            throw new KeyNotFoundException($"Unknown continent '{continentId}'.");
        if (nowUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("Sub-breach evaluation requires a UTC timestamp.", nameof(nowUtc));

        return continent.DynamicSubBreaches.Nodes
            .Where(node => node.ExpirationTimestampUtc > nowUtc)
            .ToArray();
    }
}

public sealed class ContinentCampaignProfile
{
    [JsonPropertyName("continent_id")]
    public string ContinentId { get; set; } = string.Empty;

    [JsonPropertyName("region_name")]
    public string RegionName { get; set; } = string.Empty;

    [JsonPropertyName("geo_center")]
    public GeographicCoordinate GeoCenter { get; set; } = new();

    [JsonPropertyName("campaign_nodes")]
    public List<ContinentCampaignNode> CampaignNodes { get; set; } = new();

    [JsonPropertyName("dynamic_sub_breaches")]
    public DynamicSubBreachSchedule DynamicSubBreaches { get; set; } = new();

    [JsonPropertyName("terrestrial_shelter")]
    public TerrestrialShelterProfile TerrestrialShelter { get; set; } = new();

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ContinentId) || string.IsNullOrWhiteSpace(RegionName) ||
            GeoCenter is null || CampaignNodes is null || CampaignNodes.Count == 0 ||
            DynamicSubBreaches is null || TerrestrialShelter is null)
        {
            throw new InvalidDataException("Continent identity and major data sections are required.");
        }

        GeoCenter.Validate();
        var nodeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ContinentCampaignNode node in CampaignNodes)
        {
            node.Validate();
            if (!nodeIds.Add(node.NodeId))
                throw new InvalidDataException($"Duplicate continent campaign node '{node.NodeId}'.");
        }

        DynamicSubBreaches.Validate();
        TerrestrialShelter.Validate();
    }
}

public sealed class GeographicCoordinate
{
    [JsonPropertyName("latitude")]
    public double Latitude { get; set; }

    [JsonPropertyName("longitude")]
    public double Longitude { get; set; }

    internal void Validate()
    {
        if (!double.IsFinite(Latitude) || Latitude is < -90.0 or > 90.0 ||
            !double.IsFinite(Longitude) || Longitude is < -180.0 or > 180.0)
            throw new InvalidDataException("Continent geo_center is outside valid coordinates.");
    }
}

public sealed class ContinentCampaignNode
{
    [JsonPropertyName("node_id")]
    public string NodeId { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("sequence_order")]
    public int SequenceOrder { get; set; }

    [JsonPropertyName("environmental_parameters")]
    public CampaignEnvironmentParameters EnvironmentalParameters { get; set; } = new();

    [JsonPropertyName("spawn_table")]
    public CampaignSpawnTable SpawnTable { get; set; } = new();

    [JsonPropertyName("rewards")]
    public CampaignNodeRewards Rewards { get; set; } = new();

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(NodeId) || string.IsNullOrWhiteSpace(Title) ||
            string.IsNullOrWhiteSpace(Type) || SequenceOrder <= 0 ||
            EnvironmentalParameters is null || SpawnTable is null || Rewards is null)
        {
            throw new InvalidDataException($"Campaign node '{NodeId}' has missing required values.");
        }

        EnvironmentalParameters.Validate(NodeId);
        SpawnTable.Validate(NodeId);
        Rewards.Validate(NodeId);
    }
}

public sealed class CampaignEnvironmentParameters
{
    [JsonPropertyName("palette")]
    public string Palette { get; set; } = string.Empty;

    [JsonPropertyName("breach_instability")]
    public float BreachInstability { get; set; }

    [JsonPropertyName("non_euclidean_enabled")]
    public bool NonEuclideanEnabled { get; set; }

    [JsonPropertyName("shader_override")]
    public string? ShaderOverride { get; set; }

    [JsonPropertyName("hydrodynamic_threat")]
    public bool HydrodynamicThreat { get; set; }

    internal void Validate(string ownerId)
    {
        if (string.IsNullOrWhiteSpace(Palette) ||
            !float.IsFinite(BreachInstability) ||
            BreachInstability is < 0.0f or > 1.0f)
            throw new InvalidDataException($"'{ownerId}' has invalid environmental parameters.");
    }
}

public sealed class CampaignSpawnTable
{
    [JsonPropertyName("standard_units")]
    public List<string> StandardUnits { get; set; } = new();

    [JsonPropertyName("elites_or_bosses")]
    public List<string> ElitesOrBosses { get; set; } = new();

    internal void Validate(string ownerId)
    {
        if (StandardUnits is null || ElitesOrBosses is null ||
            StandardUnits.Exists(string.IsNullOrWhiteSpace) ||
            ElitesOrBosses.Exists(string.IsNullOrWhiteSpace))
            throw new InvalidDataException($"'{ownerId}' has an invalid spawn table.");
    }
}

public sealed class CampaignNodeRewards
{
    [JsonPropertyName("completion_loot_points")]
    public int CompletionLootPoints { get; set; }

    [JsonPropertyName("refugees_rescued")]
    public int RefugeesRescued { get; set; }

    internal void Validate(string nodeId)
    {
        if (CompletionLootPoints < 0 || RefugeesRescued < 0)
            throw new InvalidDataException($"Campaign node '{nodeId}' has negative rewards.");
    }
}

public sealed class DynamicSubBreachSchedule
{
    [JsonPropertyName("clock_interval_hours")]
    public int ClockIntervalHours { get; set; }

    [JsonPropertyName("nodes")]
    public List<DynamicSubBreach> Nodes { get; set; } = new();

    internal void Validate()
    {
        if (ClockIntervalHours <= 0 || Nodes is null)
            throw new InvalidDataException("Dynamic sub-breach schedule requires a positive interval.");

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (DynamicSubBreach node in Nodes)
        {
            node.Validate();
            if (!ids.Add(node.SubBreachId))
                throw new InvalidDataException($"Duplicate sub-breach '{node.SubBreachId}'.");
        }
    }
}

public sealed class DynamicSubBreach
{
    [JsonPropertyName("sub_breach_id")]
    public string SubBreachId { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("expiration_timestamp_utc")]
    public DateTimeOffset ExpirationTimestampUtc { get; set; }

    [JsonPropertyName("environmental_parameters")]
    public CampaignEnvironmentParameters EnvironmentalParameters { get; set; } = new();

    [JsonPropertyName("spawn_table")]
    public CampaignSpawnTable SpawnTable { get; set; } = new();

    [JsonPropertyName("on_collapse_penalty")]
    public SubBreachCollapsePenalty OnCollapsePenalty { get; set; } = new();

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(SubBreachId) || string.IsNullOrWhiteSpace(Title) ||
            ExpirationTimestampUtc.Offset != TimeSpan.Zero ||
            EnvironmentalParameters is null || SpawnTable is null || OnCollapsePenalty is null)
        {
            throw new InvalidDataException($"Sub-breach '{SubBreachId}' has invalid identity or expiry.");
        }

        EnvironmentalParameters.Validate(SubBreachId);
        SpawnTable.Validate(SubBreachId);
        OnCollapsePenalty.Validate(SubBreachId);
    }
}

public sealed class SubBreachCollapsePenalty
{
    [JsonPropertyName("hq_stability_loss")]
    public float HqStabilityLoss { get; set; }

    [JsonPropertyName("permanently_locked")]
    public bool PermanentlyLocked { get; set; }

    internal void Validate(string subBreachId)
    {
        if (!float.IsFinite(HqStabilityLoss) || HqStabilityLoss < 0.0f)
            throw new InvalidDataException($"Sub-breach '{subBreachId}' has an invalid collapse penalty.");
    }
}

public sealed class TerrestrialShelterProfile
{
    [JsonPropertyName("shelter_id")]
    public string ShelterId { get; set; } = string.Empty;

    [JsonPropertyName("civilian_population")]
    public int CivilianPopulation { get; set; }

    [JsonPropertyName("morale_index")]
    public float MoraleIndex { get; set; }

    [JsonPropertyName("production_fees_loot_points")]
    public Dictionary<string, int> ProductionFeesLootPoints { get; set; } = new();

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(ShelterId) || CivilianPopulation < 0 ||
            !float.IsFinite(MoraleIndex) || MoraleIndex is < 0.0f or > 1.0f ||
            ProductionFeesLootPoints is null)
        {
            throw new InvalidDataException("Terrestrial shelter profile contains invalid values.");
        }

        foreach ((string product, int fee) in ProductionFeesLootPoints)
        {
            if (string.IsNullOrWhiteSpace(product) || fee < 0)
                throw new InvalidDataException($"Shelter '{ShelterId}' has an invalid production fee.");
        }
    }
}
