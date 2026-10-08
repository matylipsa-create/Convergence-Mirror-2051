using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Text.Json;

namespace Sinerys.Vision.Vehicles;

public sealed class VehicleChassisData
{
    [JsonPropertyName("vehicleId")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("type")]
    public string Category { get; set; } = string.Empty;

    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;

    [JsonPropertyName("terrains")]
    public string[] Terrains { get; set; } = Array.Empty<string>();

    [JsonPropertyName("slots")]
    public Dictionary<string, int> Slots { get; set; } = new();

    [JsonPropertyName("baseStats")]
    public Dictionary<string, float> BaseStats { get; set; } = new();

    [JsonPropertyName("customization")]
    public VehicleCustomizationData Customization { get; set; } = new();

    [JsonIgnore]
    public Dictionary<string, string> InstalledModules { get; } = new();

    public float GetStat(string statName) =>
        BaseStats.TryGetValue(statName, out float value) ? value : 0.0f;

    public void Validate(string expectedId)
    {
        if (!string.Equals(Id, expectedId, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(DisplayName) ||
            string.IsNullOrWhiteSpace(Category) ||
            Terrains.Length == 0 ||
            !BaseStats.ContainsKey("armor") ||
            !BaseStats.ContainsKey("firepower") ||
            !BaseStats.ContainsKey("speed") ||
            !BaseStats.ContainsKey("shield") ||
            Customization is null ||
            string.IsNullOrWhiteSpace(Customization.PrimaryColor))
        {
            throw new InvalidOperationException($"Vehicle chassis data is incomplete or mismatched: '{expectedId}'.");
        }

        foreach (float stat in BaseStats.Values)
        {
            if (!float.IsFinite(stat) || stat < 0.0f)
                throw new InvalidOperationException($"Vehicle '{Id}' contains an invalid stat.");
        }

        foreach (int slotCount in Slots.Values)
        {
            if (slotCount < 0)
                throw new InvalidOperationException($"Vehicle '{Id}' contains a negative slot count.");
        }
    }
}

public sealed class VehicleCustomizationData
{
    [JsonPropertyName("colorPrimary")]
    public string PrimaryColor { get; set; } = "#D68B32";

    [JsonPropertyName("colorSecondary")]
    public string SecondaryColor { get; set; } = "#333A42";

    [JsonPropertyName("decal")]
    public string? Decal { get; set; }
}
