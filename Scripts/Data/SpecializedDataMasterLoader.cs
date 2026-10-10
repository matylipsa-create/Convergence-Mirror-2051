using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ConquerOfDarkness.Data.DTOs;
using Godot;

namespace ConquerOfDarkness;

public sealed record SpecializedGameData(
    ArsenalMasterDto Arsenal,
    TacticalRadarDto TacticalRadar,
    BreachDirectorRulesDto BreachDirectorRules,
    FluidSwarmConfigDto FluidSwarm,
    ArsenalCatalog ArsenalCatalog);

public sealed class SpecializedDataMasterLoader
{
    public const string DefaultArsenalPath = "res://Data/Configs/arsenal_master.json";
    public const string DefaultRadarPath = "res://Data/Configs/tactical_radar.json";
    public const string DefaultBreachRulesPath = "res://Data/Configs/breach_director_rules.json";
    public const string DefaultFluidSwarmPath = "res://Data/Configs/fluid_swarm_config.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = false,
        NumberHandling = JsonNumberHandling.Strict
    };

    public SpecializedGameData LoadAll(
        ContinentCampaignProfile? campaignContinent = null,
        string arsenalPath = DefaultArsenalPath,
        string radarPath = DefaultRadarPath,
        string breachRulesPath = DefaultBreachRulesPath,
        string fluidSwarmPath = DefaultFluidSwarmPath)
    {
        GD.Print("[SpecializedDataMasterLoader] Loading specialized JSON catalogs.");
        ArsenalMasterDto arsenal = LoadRequired<ArsenalMasterDto>(arsenalPath);
        TacticalRadarDto radar = LoadRequired<TacticalRadarDto>(radarPath);
        BreachDirectorRulesDto breachRules = LoadRequired<BreachDirectorRulesDto>(breachRulesPath);
        FluidSwarmConfigDto fluidSwarm = LoadRequired<FluidSwarmConfigDto>(fluidSwarmPath);

        ArsenalCatalog existingCatalog;
        try
        {
            ValidateArsenal(arsenal, arsenalPath);
            ValidateRadar(radar, radarPath);
            ValidateBreachRules(breachRules, breachRulesPath);
            ValidateFluidSwarm(fluidSwarm, fluidSwarmPath);
            if (campaignContinent is not null)
                ValidateRadarReferences(radar, campaignContinent, radarPath);

            existingCatalog = ArsenalCatalog.Load();
            ValidateArsenalReferences(arsenal, existingCatalog, arsenalPath);
        }
        catch (InvalidDataException exception)
        {
            GD.PushError($"[SpecializedDataMasterLoader] Catalog validation failed: {exception.Message}");
            throw;
        }

        GD.Print(
            $"[SpecializedDataMasterLoader] Ready: arsenal {arsenal.Weapons.Count + arsenal.Gadgets.Count + arsenal.Consumables.Count + arsenal.ArsArmor.Count} entries, " +
            $"radar {radar.Routes.Count} routes in {radar.ContinentId}, " +
            $"swarm caps {breachRules.MaximumBosses} boss / {breachRules.MaximumElites} elites / " +
            $"{breachRules.MinimumNearbyHordeUnits}-{breachRules.MaximumNearbyHordeUnits} horde units.");
        return new SpecializedGameData(arsenal, radar, breachRules, fluidSwarm, existingCatalog);
    }

    public BreachDirectorRulesDto LoadBreachDirectorRules(string path = DefaultBreachRulesPath)
    {
        BreachDirectorRulesDto rules = LoadRequired<BreachDirectorRulesDto>(path);
        ValidateWithLogging(path, () => ValidateBreachRules(rules, path));
        return rules;
    }

    public FluidSwarmConfigDto LoadFluidSwarmConfig(string path = DefaultFluidSwarmPath)
    {
        FluidSwarmConfigDto config = LoadRequired<FluidSwarmConfigDto>(path);
        ValidateWithLogging(path, () => ValidateFluidSwarm(config, path));
        return config;
    }

    private static void ValidateWithLogging(string path, Action validate)
    {
        try
        {
            validate();
        }
        catch (InvalidDataException exception)
        {
            GD.PushError($"[SpecializedDataMasterLoader] Catalog validation failed: {exception.Message}");
            throw;
        }
    }

    private static T LoadRequired<T>(string path) where T : class
    {
        try
        {
            return JsonDataLoader.Deserialize<T>(path, JsonOptions)
                ?? throw new InvalidDataException($"Specialized catalog '{path}' is empty.");
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException)
        {
            GD.PushError($"[SpecializedDataMasterLoader] Could not load '{path}': {exception.Message}");
            throw;
        }
    }

    private static void ValidateArsenal(ArsenalMasterDto dto, string path)
    {
        if (dto.Version != "1.0.0" ||
            dto.Weapons is not { Count: > 0 } ||
            dto.Gadgets is null ||
            dto.Consumables is null ||
            dto.ArsArmor is null)
            throw InvalidCatalog(path, "version or category lists are invalid");

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ValidateItems(dto.Weapons, ids, path, "weapons");
        ValidateItems(dto.Gadgets, ids, path, "gadgets");
        ValidateItems(dto.Consumables, ids, path, "consumables");
        ValidateItems(dto.ArsArmor, ids, path, "ars_armor");
    }

    private static void ValidateItems(
        IReadOnlyList<ArsenalMasterItemDto> items,
        HashSet<string> ids,
        string path,
        string category)
    {
        foreach (ArsenalMasterItemDto? item in items)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Id) ||
                string.IsNullOrWhiteSpace(item.Name) || !ids.Add(item.Id))
                throw InvalidCatalog(path, $"'{category}' contains an invalid or duplicate item");
        }
    }

    private static void ValidateArsenalReferences(
        ArsenalMasterDto dto,
        ArsenalCatalog catalog,
        string path)
    {
        ValidateArsenalCategory(dto.Weapons, ArsenalCategory.Weapon, catalog, path);
        ValidateArsenalCategory(dto.Gadgets, ArsenalCategory.Gadget, catalog, path);
        ValidateArsenalCategory(dto.Consumables, ArsenalCategory.Consumable, catalog, path);
        ValidateArsenalCategory(dto.ArsArmor, ArsenalCategory.ArsArmor, catalog, path);
    }

    private static void ValidateArsenalCategory(
        IReadOnlyList<ArsenalMasterItemDto> items,
        ArsenalCategory category,
        ArsenalCatalog catalog,
        string path)
    {
        foreach (ArsenalMasterItemDto item in items)
        {
            if (!catalog.TryGet(item.Id, out ArsenalItem? actual) ||
                actual is null ||
                actual.Category != category ||
                !string.Equals(actual.Name, item.Name, StringComparison.Ordinal))
                throw new InvalidDataException(
                    $"Arsenal master item '{item.Id}' in '{path}' does not match its source entry.");
        }
    }

    private static void ValidateRadarReferences(
        TacticalRadarDto dto,
        ContinentCampaignProfile continent,
        string path)
    {
        if (!string.Equals(dto.ContinentId, continent.ContinentId, StringComparison.OrdinalIgnoreCase))
            throw InvalidCatalog(path, $"continent '{dto.ContinentId}' does not match '{continent.ContinentId}'");

        foreach (TacticalRadarRouteDto route in dto.Routes)
        {
            bool found = continent.CampaignNodes.Exists(node =>
                string.Equals(node.NodeId, route.NodeId, StringComparison.OrdinalIgnoreCase));
            found |= continent.DynamicSubBreaches.Nodes.Exists(node =>
                string.Equals(node.SubBreachId, route.NodeId, StringComparison.OrdinalIgnoreCase));
            if (!found)
                throw InvalidCatalog(path, $"route '{route.NodeId}' is not present in the campaign catalog");
        }
    }

    private static void ValidateRadar(TacticalRadarDto dto, string path)
    {
        if (dto.Version != "1.0.0" ||
            string.IsNullOrWhiteSpace(dto.ContinentId) ||
            string.IsNullOrWhiteSpace(dto.RegionName) ||
            dto.GeoCenter is null ||
            !double.IsFinite(dto.GeoCenter.Latitude) || dto.GeoCenter.Latitude is < -90.0 or > 90.0 ||
            !double.IsFinite(dto.GeoCenter.Longitude) || dto.GeoCenter.Longitude is < -180.0 or > 180.0 ||
            dto.Routes is not { Count: > 0 })
            throw InvalidCatalog(path, "identity, geographic center, or routes are invalid");

        var routeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (TacticalRadarRouteDto? route in dto.Routes)
        {
            if (route is null || string.IsNullOrWhiteSpace(route.NodeId) ||
                string.IsNullOrWhiteSpace(route.Palette) ||
                route.RouteState is not ("safe" or "active_breach") ||
                !IsHexColor(route.ShaderColorHex) || !routeIds.Add(route.NodeId))
                throw InvalidCatalog(path, "a route has invalid identity, state, palette, or color");
        }
    }

    private static void ValidateBreachRules(BreachDirectorRulesDto dto, string path)
    {
        if (dto.Version != "1.0.0" ||
            !float.IsFinite(dto.ImaginaryStabilityThreshold) ||
            !float.IsFinite(dto.StableStabilityThreshold) ||
            dto.ImaginaryStabilityThreshold is <= 0.0f or >= 1.0f ||
            dto.StableStabilityThreshold <= dto.ImaginaryStabilityThreshold ||
            dto.StableStabilityThreshold > 1.0f ||
            !float.IsFinite(dto.LowStabilitySpawnPressure) ||
            !float.IsFinite(dto.StableSpawnPressure) ||
            dto.LowStabilitySpawnPressure <= 0.0f ||
            dto.StableSpawnPressure < 1.0f ||
            dto.MaximumScreenUnits is < 40 or > 300 ||
            dto.MaximumBosses != 1 ||
            dto.MaximumElites != 3 ||
            dto.MinimumNearbyHordeUnits is < 40 or > 60 ||
            dto.MaximumNearbyHordeUnits is < 40 or > 60 ||
            dto.MaximumNearbyHordeUnits < dto.MinimumNearbyHordeUnits ||
            dto.MaximumScreenUnits < dto.MaximumNearbyHordeUnits +
                dto.MaximumElites + dto.MaximumBosses)
            throw InvalidCatalog(path, "breach thresholds, pressure, or spawn limits are invalid");
    }

    private static void ValidateFluidSwarm(FluidSwarmConfigDto dto, string path)
    {
        if (dto.Version != "1.0.0" ||
            !float.IsFinite(dto.CohesionSpeed) || dto.CohesionSpeed <= 0.0f ||
            !float.IsFinite(dto.ExplosionDispersion) || dto.ExplosionDispersion is <= 0.0f or > 1.0f ||
            !float.IsFinite(dto.RecohereDelaySeconds) || dto.RecohereDelaySeconds < 0.0f ||
            !float.IsFinite(dto.LodDistanceMeters) || dto.LodDistanceMeters <= 0.0f ||
            !float.IsFinite(dto.FarLodDensityMultiplier) ||
            dto.FarLodDensityMultiplier is < 0.0f or > 1.0f ||
            !float.IsFinite(dto.MaximumRenderDistanceMeters) ||
            dto.MaximumRenderDistanceMeters <= dto.LodDistanceMeters)
            throw InvalidCatalog(path, "fluid-swarm timing, density, or distance settings are invalid");
    }

    private static bool IsHexColor(string value) =>
        value.Length == 7 && value[0] == '#' &&
        uint.TryParse(
            value.AsSpan(1),
            System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture,
            out _);

    private static InvalidDataException InvalidCatalog(string path, string reason) =>
        new($"Specialized catalog '{path}' is invalid: {reason}.");
}
