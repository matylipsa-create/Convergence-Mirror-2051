using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.Social;

public partial class FactionConsequencesResolver : Node
{
    private readonly Dictionary<string, float> _factionTrust = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UnitedWorldCoalition"] = 0.52f,
        ["RogueParamilitaries"] = 0.31f,
        ["Syndicates"] = 0.24f,
        ["IndependentSettlements"] = 0.47f
    };

    public IReadOnlyDictionary<string, float> FactionTrust => _factionTrust;

    public void AdjustTrust(string factionName, float delta)
    {
        if (string.IsNullOrWhiteSpace(factionName))
        {
            return;
        }

        if (!_factionTrust.ContainsKey(factionName))
        {
            _factionTrust[factionName] = 0.5f;
        }

        _factionTrust[factionName] = Mathf.Clamp(_factionTrust[factionName] + delta, 0.0f, 1.0f);
    }

    public string ResolveConsequence(float horizonDistortion, float scarcity, float morale)
    {
        float totalPressure = Mathf.Clamp(horizonDistortion * 0.45f + scarcity * 0.35f + morale * 0.20f, 0.0f, 1.0f);

        if (totalPressure > 0.78f)
        {
            return "Faction collapse: military blocs fracture and syndicates seize supply zones.";
        }

        if (totalPressure > 0.52f)
        {
            return "Political drift: coalition patrols withdraw while rogue cliques expand their influence.";
        }

        if (totalPressure > 0.25f)
        {
            return "Tense equilibrium: all factions test the perimeter but avoid outright war.";
        }

        return "Stable posture: local trust holds, and diplomatic routes remain open for supply transfer.";
    }

    public float GetFactionTrust(string factionName)
    {
        if (string.IsNullOrWhiteSpace(factionName))
        {
            return 0.0f;
        }

        return _factionTrust.TryGetValue(factionName, out float value) ? value : 0.0f;
    }
}
