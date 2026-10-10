using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ConquerOfDarkness.Data.DTOs;

public sealed record TacticalRadarDto
{
    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("continent_id")]
    public string ContinentId { get; init; } = string.Empty;

    [JsonPropertyName("region_name")]
    public string RegionName { get; init; } = string.Empty;

    [JsonPropertyName("geo_center")]
    public TacticalRadarGeoCenterDto GeoCenter { get; init; } = new();

    [JsonPropertyName("routes")]
    public List<TacticalRadarRouteDto> Routes { get; init; } = new();
}

public sealed record TacticalRadarGeoCenterDto
{
    [JsonPropertyName("latitude")]
    public double Latitude { get; init; }

    [JsonPropertyName("longitude")]
    public double Longitude { get; init; }
}

public sealed record TacticalRadarRouteDto
{
    [JsonPropertyName("node_id")]
    public string NodeId { get; init; } = string.Empty;

    [JsonPropertyName("route_state")]
    public string RouteState { get; init; } = string.Empty;

    [JsonPropertyName("palette")]
    public string Palette { get; init; } = string.Empty;

    [JsonPropertyName("shader_color_hex")]
    public string ShaderColorHex { get; init; } = string.Empty;
}
