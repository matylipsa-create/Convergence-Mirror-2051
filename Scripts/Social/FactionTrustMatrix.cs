using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public sealed class FactionTrustMatrix
{
    private readonly Dictionary<string, float> _trust;
    private readonly Dictionary<string, float> _fear;
    private readonly Dictionary<string, float> _opportunism;

    public FactionTrustMatrix()
    {
        _trust = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
        {
            ["settlers"] = 0.5f,
            ["scavengers"] = 0.35f,
            ["raiders"] = 0.15f
        };

        _fear = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
        {
            ["settlers"] = 0.4f,
            ["scavengers"] = 0.55f,
            ["raiders"] = 0.7f
        };

        _opportunism = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase)
        {
            ["settlers"] = 0.2f,
            ["scavengers"] = 0.6f,
            ["raiders"] = 0.9f
        };
    }

    public IReadOnlyDictionary<string, float> Trust => _trust;
    public IReadOnlyDictionary<string, float> Fear => _fear;
    public IReadOnlyDictionary<string, float> Opportunism => _opportunism;

    public void UpdateFaction(string factionId, float trustDelta, float fearDelta, float opportunismDelta)
    {
        if (string.IsNullOrWhiteSpace(factionId))
        {
            return;
        }

        _trust[factionId] = Mathf.Clamp(_trust.GetValueOrDefault(factionId, 0.5f) + trustDelta, -1.0f, 1.0f);
        _fear[factionId] = Mathf.Clamp(_fear.GetValueOrDefault(factionId, 0.5f) + fearDelta, 0.0f, 1.0f);
        _opportunism[factionId] = Mathf.Clamp(_opportunism.GetValueOrDefault(factionId, 0.5f) + opportunismDelta, 0.0f, 1.0f);
    }

    public float GetTrust(string factionId)
    {
        return _trust.TryGetValue(factionId, out float trust) ? trust : 0.0f;
    }

    public string GetPoliticalClimate(string currentCity)
    {
        if (string.IsNullOrWhiteSpace(currentCity))
        {
            return "volatile";
        }

        float averageTrust = 0.0f;
        foreach (float value in _trust.Values)
        {
            averageTrust += value;
        }

        averageTrust /= Math.Max(1, _trust.Count);
        return averageTrust >= 0.5f ? "stable" : "volatile";
    }

    public Godot.Collections.Dictionary ExportState()
    {
        Godot.Collections.Dictionary state = new();
        state["trust"] = ToDictionary(_trust);
        state["fear"] = ToDictionary(_fear);
        state["opportunism"] = ToDictionary(_opportunism);
        return state;
    }

    private static Godot.Collections.Dictionary ToDictionary(Dictionary<string, float> source)
    {
        Godot.Collections.Dictionary dictionary = new();
        foreach (KeyValuePair<string, float> pair in source)
        {
            dictionary[pair.Key] = pair.Value;
        }

        return dictionary;
    }
}
