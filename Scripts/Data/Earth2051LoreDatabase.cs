using System;
using System.Collections.Generic;
using System.Text.Json;

namespace ConquerOfDarkness.Data;

public sealed class Earth2051LoreDatabase
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public string RegionName { get; set; } = "Eurasia";
    public int DegradationLevel { get; set; }
    public string GenevaIncidentLog { get; set; } =
        "En 2051, una célula rebelde del CERN intentó un salto FTL. " +
        "El impacto de un misil atómico reaccionó en cadena con el motor FTL, " +
        "rasgando la membrana dimensional y mutando Eurasia.";
    public List<string> KnownAnomalies { get; set; } = new()
    {
        "Fisión bio-nuclear",
        "Arquitectura de vóxeles colapsados",
        "Invasores del Omniverso (The Convergence)"
    };

    public string Serialize()
    {
        Validate();
        return JsonSerializer.Serialize(this, JsonOptions);
    }

    public static Earth2051LoreDatabase Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new ArgumentException("Lore JSON cannot be empty.", nameof(json));
        }

        Earth2051LoreDatabase lore = JsonSerializer.Deserialize<Earth2051LoreDatabase>(json, JsonOptions)
            ?? throw new JsonException("Lore JSON did not contain a lore database object.");
        lore.Validate();
        return lore;
    }

    public bool ContainsAnomaly(string anomalyName)
    {
        if (string.IsNullOrWhiteSpace(anomalyName))
        {
            return false;
        }

        foreach (string anomaly in KnownAnomalies)
        {
            if (string.Equals(anomaly, anomalyName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(RegionName))
        {
            throw new ArgumentException("Lore region name cannot be empty.", nameof(RegionName));
        }

        if (DegradationLevel is < 0 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(DegradationLevel),
                "Degradation level must be between 0 and 100.");
        }

        if (string.IsNullOrWhiteSpace(GenevaIncidentLog))
        {
            throw new ArgumentException("Geneva incident log cannot be empty.", nameof(GenevaIncidentLog));
        }

        if (KnownAnomalies is null)
        {
            throw new ArgumentException("Known anomalies cannot be null.", nameof(KnownAnomalies));
        }

        foreach (string? anomaly in KnownAnomalies)
        {
            if (string.IsNullOrWhiteSpace(anomaly))
            {
                throw new ArgumentException("Known anomaly names cannot be empty.", nameof(KnownAnomalies));
            }
        }
    }
}
