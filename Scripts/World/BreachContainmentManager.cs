using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Godot;
using ConquerOfDarkness.Data;

namespace ConquerOfDarkness.World;

public enum JineteDominante
{
    Reverso,
    Reaper,
    Breeders,
    Nightmare
}

public sealed record BreachDefinition(string Id, string DisplayName, JineteDominante DominantRider);

[GlobalClass]
public partial class BreachContainmentManager : Node
{
    private static readonly IReadOnlyDictionary<string, BreachDefinition> Breaches = BuildBreaches();
    private readonly HashSet<string> _containedBreaches = new(StringComparer.OrdinalIgnoreCase);
    private WorldStateLedger? _ledger;
    private BreachDefinition? _activeEncounter;

    [Signal]
    public delegate void EncounterStartedEventHandler(string breachId, int rider, int seed);

    [Signal]
    public delegate void BreachContainedEventHandler(string breachId, int rider);

    public string? ActiveBreachId => _activeEncounter?.Id;
    public string? ActiveRider => _activeEncounter?.DominantRider.ToString();
    public int ContainedCount => _containedBreaches.Count;
    public static IReadOnlyCollection<BreachDefinition> AllBreaches =>
        (IReadOnlyCollection<BreachDefinition>)Breaches.Values;

    public void BindLedger(WorldStateLedger ledger)
    {
        ArgumentNullException.ThrowIfNull(ledger);
        ledger.Validate();
        _ledger = ledger;
        _containedBreaches.Clear();
        foreach (string breachId in ledger.ResolvedSubBreaches)
            _containedBreaches.Add(breachId);
    }

    public bool TryBeginEncounter(
        string breachId,
        bool evolisEnabled,
        bool heavySlowLoadout,
        int seed,
        out JineteDominante selectedRider)
    {
        selectedRider = default;
        if (!HasAuthority() || _activeEncounter is not null ||
            string.IsNullOrWhiteSpace(breachId) ||
            !Breaches.TryGetValue(breachId, out BreachDefinition? canonical) ||
            _containedBreaches.Contains(breachId))
        {
            return false;
        }

        selectedRider = evolisEnabled
            ? SelectAdaptiveRider(canonical.DominantRider, heavySlowLoadout, breachId, seed)
            : canonical.DominantRider;
        _activeEncounter = canonical with { DominantRider = selectedRider };
        EmitSignal(SignalName.EncounterStarted, breachId, (int)selectedRider, seed);
        return true;
    }

    public bool TryContainActiveBreach(JineteDominante defeatedRider)
    {
        if (!HasAuthority() || _activeEncounter is null ||
            _activeEncounter.DominantRider != defeatedRider ||
            _containedBreaches.Contains(_activeEncounter.Id))
        {
            return false;
        }

        string breachId = _activeEncounter.Id;
        if (_ledger is not null)
        {
            bool recorded = _ledger.RecordBreachContainment(breachId);
            if (!recorded)
            {
                _containedBreaches.Add(breachId);
                _activeEncounter = null;
                return false;
            }

            try
            {
                _ledger.Save();
            }
            catch
            {
                _ledger.ResolvedSubBreaches.RemoveAll(
                    id => string.Equals(id, breachId, StringComparison.OrdinalIgnoreCase));
                _ledger.ActiveBreachesCollapsedCount--;
                throw;
            }
        }

        _containedBreaches.Add(breachId);
        _activeEncounter = null;
        EmitSignal(SignalName.BreachContained, breachId, (int)defeatedRider);
        return true;
    }

    public void CancelActiveEncounter()
    {
        if (!HasAuthority())
            throw new InvalidOperationException("Only the host may cancel a breach encounter.");
        _activeEncounter = null;
    }

    public static BreachDefinition GetBreach(string breachId) =>
        Breaches.TryGetValue(breachId, out BreachDefinition? breach)
            ? breach
            : throw new KeyNotFoundException($"Unknown breach '{breachId}'.");

    private static JineteDominante SelectAdaptiveRider(
        JineteDominante canonical,
        bool heavySlowLoadout,
        string breachId,
        int seed)
    {
        JineteDominante[] candidates = heavySlowLoadout
            ? new[] { JineteDominante.Reverso, JineteDominante.Nightmare }
            : new[] { JineteDominante.Reverso, JineteDominante.Reaper, JineteDominante.Breeders, JineteDominante.Nightmare };

        uint stableSeed = unchecked((uint)seed);
        foreach (char character in breachId)
            stableSeed = unchecked((stableSeed ^ character) * 16_777_619);

        var random = new Random(unchecked((int)stableSeed));
        JineteDominante selected = candidates[random.Next(candidates.Length)];
        if (selected == canonical && candidates.Length > 1)
            selected = candidates[(Array.IndexOf(candidates, selected) + 1) % candidates.Length];
        return selected;
    }

    private static IReadOnlyDictionary<string, BreachDefinition> BuildBreaches()
    {
        BreachDefinition[] definitions =
        {
            new("geneva_cern", "Geneva (CERN)", JineteDominante.Reverso),
            new("mariana_trench", "Mariana Trench", JineteDominante.Reaper),
            new("amazon", "Amazon", JineteDominante.Breeders),
            new("alps", "Alps", JineteDominante.Nightmare),
            new("south_atlantic", "South Atlantic", JineteDominante.Reaper),
            new("himalayas", "Himalayas", JineteDominante.Nightmare),
            new("sahara", "Sahara", JineteDominante.Breeders),
            new("siberia", "Siberia", JineteDominante.Reaper),
            new("andes", "Andes", JineteDominante.Breeders),
            new("antarctica", "Antarctica", JineteDominante.Nightmare)
        };

        var catalog = new Dictionary<string, BreachDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (BreachDefinition definition in definitions)
        {
            if (!catalog.TryAdd(definition.Id, definition))
                throw new InvalidOperationException($"Duplicate breach id '{definition.Id}'.");
        }

        return new ReadOnlyDictionary<string, BreachDefinition>(catalog);
    }

    private static bool HasAuthority()
    {
        P2PNetworkManager? network = P2PNetworkManager.Instance;
        return network is null || !network.IsNetworkActive || network.IsHost;
    }
}
