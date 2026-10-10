using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ConquerOfDarkness.Data.DTOs;

public sealed record ArsenalMasterDto
{
    [JsonPropertyName("version")]
    public string Version { get; init; } = string.Empty;

    [JsonPropertyName("weapons")]
    public List<ArsenalMasterItemDto> Weapons { get; init; } = new();

    [JsonPropertyName("gadgets")]
    public List<ArsenalMasterItemDto> Gadgets { get; init; } = new();

    [JsonPropertyName("consumables")]
    public List<ArsenalMasterItemDto> Consumables { get; init; } = new();

    [JsonPropertyName("ars_armor")]
    public List<ArsenalMasterItemDto> ArsArmor { get; init; } = new();
}

public sealed record ArsenalMasterItemDto
{
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;
}
