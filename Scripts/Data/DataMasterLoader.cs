using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ConquerOfDarkness;

public sealed class DataMasterLoader
{
    public const string DefaultAberrationsPath = "res://Data/Enemies/aberrations_database.json";
    public const string DefaultContinentPath = "res://Data/Campaign/continent_asia_east.json";
    public const string DefaultPopulationPath = "res://Data/NPCs/npc_population_database.json";

    public AberrationCatalog Aberrations { get; private set; } = null!;
    public ContinentCampaignProfile Continent { get; private set; } = null!;
    public NpcPopulationCatalog Population { get; private set; } = null!;
    public WorldStateLedger WorldState { get; private set; } = null!;
    private CampaignContinentCatalog _continents = null!;
    public CampaignContinentCatalog Continents
    {
        get
        {
            EnsureLoaded();
            return _continents;
        }
    }

    public bool IsLoaded => Aberrations is not null && Continent is not null &&
                            Population is not null && WorldState is not null &&
                            _continents is not null;

    public void LoadAllGameSystems(
        string aberrationsPath = DefaultAberrationsPath,
        string continentPath = DefaultContinentPath,
        string populationPath = DefaultPopulationPath)
    {
        GD.Print("[DataMasterLoader] Loading aberration, continent, population, and world state data.");

        AberrationCatalog aberrations = AberrationCatalog.Load(aberrationsPath);
        CampaignContinentCatalog continents = CampaignContinentCatalog.Load(continentPath);
        NpcPopulationCatalog population = NpcPopulationCatalog.Load(populationPath);
        WorldStateLedger worldState = WorldStateLedger.Load();
        if (!continents.TryGet("asia_east", out ContinentCampaignProfile? continent) ||
            continent is null)
        {
            throw new InvalidOperationException(
                "Loaded continent catalog does not contain the required 'asia_east' region.");
        }

        ValidateSpawnReferences(continent, aberrations);
        Aberrations = aberrations;
        _continents = continents;
        Continent = continent;
        Population = population;
        WorldState = worldState;
        GD.Print(
            $"[DataMasterLoader] Ready: {Aberrations.Profiles.Count} aberrations, " +
            $"{Continent.CampaignNodes.Count} story nodes, " +
            $"{Population.Profiles.Count} population profiles.");
    }

    public IReadOnlyList<DynamicSubBreach> GetActiveSubBreaches(DateTimeOffset nowUtc)
    {
        IReadOnlyList<DynamicSubBreach> active =
            GetLoadedContinents().GetActiveSubBreaches(Continent.ContinentId, nowUtc);
        var available = new List<DynamicSubBreach>(active.Count);
        foreach (DynamicSubBreach subBreach in active)
        {
            if (!WorldState.ResolvedSubBreaches.Contains(
                    subBreach.SubBreachId,
                    StringComparer.OrdinalIgnoreCase))
            {
                available.Add(subBreach);
            }
        }

        return available;
    }

    public bool TryPurchaseShelterProduction(string productId)
    {
        EnsureLoaded();
        WorldStateLedger updated = WorldState.CreateCopy();
        if (!updated.TryPurchaseShelterProduction(productId, Continent.TerrestrialShelter))
            return false;

        updated.Save();
        WorldState = updated;
        return true;
    }

    public bool RecordSubBreachCollapse(string subBreachId)
    {
        EnsureLoaded();
        DynamicSubBreach? subBreach = Continent.DynamicSubBreaches.Nodes.Find(
            candidate => string.Equals(
                candidate.SubBreachId,
                subBreachId,
                StringComparison.OrdinalIgnoreCase));
        if (subBreach is null)
            throw new KeyNotFoundException($"Unknown sub-breach '{subBreachId}'.");
        if (subBreach.ExpirationTimestampUtc <= DateTimeOffset.UtcNow)
            throw new InvalidOperationException(
                $"Sub-breach '{subBreachId}' has expired and cannot be collapsed.");

        WorldStateLedger updated = WorldState.CreateCopy();
        if (!updated.RecordSubBreachCollapse(subBreach))
            return false;

        updated.Save();
        WorldState = updated;
        return true;
    }

    public int ApplyAberrationRendering(string aberrationId, Node3D visualRoot)
    {
        EnsureLoaded();
        ArgumentNullException.ThrowIfNull(visualRoot);
        if (!Aberrations.TryGet(aberrationId, out AberrationProfile? profile) ||
            profile is null)
        {
            throw new KeyNotFoundException($"Unknown aberration '{aberrationId}'.");
        }

        Color emission = profile.Rendering.GetEmissionColor();
        int appliedCount = 0;
        ApplyAberrationRenderingRecursive(
            visualRoot,
            profile.Rendering.WireframeJitterIntensity,
            emission,
            ref appliedCount);
        if (appliedCount == 0)
        {
            throw new InvalidOperationException(
                $"Visual root '{visualRoot.Name}' has no Point-Line renderer to apply aberration rendering.");
        }

        return appliedCount;
    }

    private static void ValidateSpawnReferences(
        ContinentCampaignProfile continent,
        AberrationCatalog aberrations)
    {
        foreach (ContinentCampaignNode node in continent.CampaignNodes)
            ValidateEliteReferences(node.SpawnTable, node.NodeId, aberrations);
        foreach (DynamicSubBreach subBreach in continent.DynamicSubBreaches.Nodes)
            ValidateEliteReferences(subBreach.SpawnTable, subBreach.SubBreachId, aberrations);
    }

    private static void ValidateEliteReferences(
        CampaignSpawnTable spawnTable,
        string ownerId,
        AberrationCatalog aberrations)
    {
        foreach (string id in spawnTable.ElitesOrBosses)
        {
            if (!aberrations.TryGet(id, out _))
                throw new InvalidOperationException(
                    $"Campaign entry '{ownerId}' references unknown aberration '{id}'.");
        }
    }

    private static void ApplyAberrationRenderingRecursive(
        Node node,
        float instability,
        Color emission,
        ref int appliedCount)
    {
        switch (node)
        {
            case Sinerys.Vision.Visuals.PointLineSystem.PointCloudRenderer points:
                points.SetVisualParameters(instability, emission);
                appliedCount++;
                break;
            case Sinerys.Vision.Visuals.PointLineSystem.LineChainRenderer lines:
                lines.SetVisualParameters(instability, emission);
                appliedCount++;
                break;
        }

        for (int index = 0; index < node.GetChildCount(); index++)
            ApplyAberrationRenderingRecursive(node.GetChild(index), instability, emission, ref appliedCount);
    }

    private void EnsureLoaded()
    {
        if (Aberrations is null || Continent is null || Population is null ||
            WorldState is null || _continents is null)
            throw new InvalidOperationException("LoadAllGameSystems must complete before using loaded data.");
    }

    private CampaignContinentCatalog GetLoadedContinents()
    {
        EnsureLoaded();
        return _continents;
    }
}
