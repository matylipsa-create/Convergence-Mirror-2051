using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.ObjectModel;
using Godot;
using ConquerOfDarkness.Data;

namespace ConquerOfDarkness.Equipment;

public enum AegisCustomizationSlot
{
    Arms,
    Torso,
    Legs,
    Core,
    Weapon,
    Shield,
    Unleashed
}

public sealed record AegisSetDefinition(
    AegisArchetype Archetype,
    string DisplayName,
    string Advantage,
    string Tradeoff,
    MutagenType CoreProfile,
    IReadOnlyDictionary<AegisCustomizationSlot, string> Pieces);

[GlobalClass]
public partial class AegisCustomizationManager : Node
{
    private static readonly IReadOnlyDictionary<AegisArchetype, AegisSetDefinition> Sets =
        BuildCatalog();
    private static readonly IReadOnlyDictionary<string, (AegisArchetype Archetype, AegisCustomizationSlot Slot)>
        PieceCatalog = BuildPieceCatalog();

    private readonly Dictionary<AegisCustomizationSlot, string> _equippedPieces = new();
    private readonly HashSet<string> _unlockedPieces =
        new(GetSet(AegisArchetype.Exodia).Pieces.Values, StringComparer.Ordinal);

    [Signal]
    public delegate void LoadoutChangedEventHandler(int archetype, int compatiblePieceCount, int milestone);

    public AegisArchetype CurrentArchetype { get; private set; } = AegisArchetype.Exodia;
    public int CompatiblePieceCount => GetCompatiblePieceCount(CurrentArchetype);
    public int CurrentMilestone => GetMilestone(CompatiblePieceCount);
    public IReadOnlyDictionary<AegisCustomizationSlot, string> EquippedPieces =>
        new ReadOnlyDictionary<AegisCustomizationSlot, string>(_equippedPieces);
    public IReadOnlyCollection<string> UnlockedPieces => Array.AsReadOnly(_unlockedPieces.ToArray());

    public static IReadOnlyCollection<AegisSetDefinition> AllSets =>
        (IReadOnlyCollection<AegisSetDefinition>)Sets.Values;

    public bool TrySelectSet(AegisArchetype archetype)
    {
        if (!Sets.ContainsKey(archetype))
            return false;

        CurrentArchetype = archetype;
        EmitLoadoutChanged();
        return true;
    }

    public bool TryEquip(AegisCustomizationSlot slot, string pieceId)
    {
        if (!Enum.IsDefined(slot) || string.IsNullOrWhiteSpace(pieceId) ||
            !_unlockedPieces.Contains(pieceId) ||
            !PieceCatalog.TryGetValue(pieceId, out (AegisArchetype Archetype, AegisCustomizationSlot Slot) piece) ||
            piece.Slot != slot)
        {
            return false;
        }

        _equippedPieces[slot] = pieceId;
        EmitLoadoutChanged();
        return true;
    }

    public bool TryUnlockPiece(string pieceId)
    {
        if (string.IsNullOrWhiteSpace(pieceId) || !PieceCatalog.ContainsKey(pieceId))
            return false;

        return _unlockedPieces.Add(pieceId);
    }

    public void LoadProgress(PlayerProgressData progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        progress.Validate();
        var unlockedPieces = new HashSet<string>(StringComparer.Ordinal);
        foreach (string pieceId in progress.UnlockedAegisModules)
        {
            if (!PieceCatalog.ContainsKey(pieceId))
                throw new InvalidOperationException($"Saved A.E.G.I.S. module '{pieceId}' is unknown.");
            unlockedPieces.Add(pieceId);
        }
        if (unlockedPieces.Count == 0)
        {
            foreach (string pieceId in GetSet(AegisArchetype.Exodia).Pieces.Values)
                unlockedPieces.Add(pieceId);
        }

        var equippedPieces = new Dictionary<AegisCustomizationSlot, string>();
        foreach ((AegisCustomizationSlot slot, string pieceId) in progress.EquippedAegisPieces)
        {
            if (!PieceCatalog.TryGetValue(pieceId, out var piece) ||
                piece.Slot != slot ||
                !unlockedPieces.Contains(pieceId))
            {
                throw new InvalidOperationException(
                    $"Saved A.E.G.I.S. piece '{pieceId}' is invalid, incompatible or locked.");
            }

            equippedPieces.Add(slot, pieceId);
        }

        CurrentArchetype = progress.AegisArchetype;
        _unlockedPieces.Clear();
        _unlockedPieces.UnionWith(unlockedPieces);
        _equippedPieces.Clear();
        foreach ((AegisCustomizationSlot slot, string pieceId) in equippedPieces)
            _equippedPieces.Add(slot, pieceId);
        EmitLoadoutChanged();
    }

    public void SaveProgress(PlayerProgressData progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        progress.AegisArchetype = CurrentArchetype;
        progress.UnlockedAegisModules =
            _unlockedPieces.OrderBy(pieceId => pieceId, StringComparer.Ordinal).ToList();
        progress.EquippedAegisPieces = new Dictionary<AegisCustomizationSlot, string>(_equippedPieces);
        progress.Validate();
    }

    public int GetCompatiblePieceCount(AegisArchetype archetype)
    {
        if (!Sets.TryGetValue(archetype, out AegisSetDefinition? set))
            throw new ArgumentOutOfRangeException(nameof(archetype), archetype, "Unknown A.E.G.I.S. set.");

        int count = 0;
        foreach ((AegisCustomizationSlot slot, string pieceId) in set.Pieces)
        {
            if (_equippedPieces.TryGetValue(slot, out string? equipped) &&
                string.Equals(equipped, pieceId, StringComparison.Ordinal))
            {
                count++;
            }
        }

        return count;
    }

    public static int GetMilestone(int compatiblePieceCount) =>
        compatiblePieceCount switch
        {
            >= 7 => 7,
            >= 4 => 4,
            >= 2 => 2,
            _ => 0
        };

    public static AegisSetDefinition GetSet(AegisArchetype archetype) =>
        Sets.TryGetValue(archetype, out AegisSetDefinition? set)
            ? set
            : throw new ArgumentOutOfRangeException(nameof(archetype), archetype, "Unknown A.E.G.I.S. set.");

    private static IReadOnlyDictionary<AegisArchetype, AegisSetDefinition> BuildCatalog()
    {
        var catalog = new Dictionary<AegisArchetype, AegisSetDefinition>
        {
            [AegisArchetype.Exodia] = CreateSet(
                AegisArchetype.Exodia, "Exodia", "Adaptive responses", "No peak specialization",
                MutagenType.BiologicalPilotMirror),
            [AegisArchetype.Nightmare] = CreateSet(
                AegisArchetype.Nightmare, "Nightmare", "Targeting disruption", "Lower durability",
                MutagenType.NightmareMutagen),
            [AegisArchetype.Breeders] = CreateSet(
                AegisArchetype.Breeders, "Breeders", "Area control", "Lower burst damage",
                MutagenType.BreedersMutagen),
            [AegisArchetype.Reaper] = CreateSet(
                AegisArchetype.Reaper, "Reaper", "Close-range execution", "Requires exposure",
                MutagenType.ReaperMutagen),
            [AegisArchetype.Reverso] = CreateSet(
                AegisArchetype.Reverso, "Reverso", "Displacement and interruption", "Lower sustained damage",
                MutagenType.ReversoMutagen),
            [AegisArchetype.Omnios] = CreateSet(
                AegisArchetype.Omnios, "Omnios", "Endgame synchronization", "Late unlock and resource cost",
                MutagenType.OmniosMutagen),
            [AegisArchetype.DarkAeon] = CreateSet(
                AegisArchetype.DarkAeon, "Dark Aeon", "Anomaly specialization", "No universal stat advantage",
                MutagenType.AegisAiOverclock)
        };

        if (catalog.Count != 7)
            throw new InvalidOperationException("A.E.G.I.S. catalog must contain exactly seven sets.");

        foreach (AegisSetDefinition set in catalog.Values)
        {
            if (set.Pieces.Count != 7)
                throw new InvalidOperationException($"Set '{set.DisplayName}' must define exactly seven pieces.");
        }

        return new ReadOnlyDictionary<AegisArchetype, AegisSetDefinition>(catalog);
    }

    private static IReadOnlyDictionary<string, (AegisArchetype Archetype, AegisCustomizationSlot Slot)>
        BuildPieceCatalog()
    {
        var catalog = new Dictionary<string, (AegisArchetype, AegisCustomizationSlot)>(
            StringComparer.Ordinal);
        foreach (AegisSetDefinition set in Sets.Values)
        {
            foreach ((AegisCustomizationSlot slot, string pieceId) in set.Pieces)
            {
                if (!catalog.TryAdd(pieceId, (set.Archetype, slot)))
                    throw new InvalidOperationException($"Duplicate A.E.G.I.S. piece id '{pieceId}'.");
            }
        }

        return new ReadOnlyDictionary<string, (AegisArchetype, AegisCustomizationSlot)>(catalog);
    }

    private static AegisSetDefinition CreateSet(
        AegisArchetype archetype,
        string displayName,
        string advantage,
        string tradeoff,
        MutagenType coreProfile)
    {
        string prefix = archetype.ToString().ToLowerInvariant();
        var pieces = new Dictionary<AegisCustomizationSlot, string>
        {
            [AegisCustomizationSlot.Arms] = $"{prefix}_arms",
            [AegisCustomizationSlot.Torso] = $"{prefix}_torso",
            [AegisCustomizationSlot.Legs] = $"{prefix}_legs",
            [AegisCustomizationSlot.Core] = $"core_{ToSnakeCase(coreProfile.ToString())}",
            [AegisCustomizationSlot.Weapon] = $"{prefix}_weapon",
            [AegisCustomizationSlot.Shield] = $"{prefix}_shield",
            [AegisCustomizationSlot.Unleashed] = $"{prefix}_unleashed"
        };

        return new AegisSetDefinition(
            archetype,
            displayName,
            advantage,
            tradeoff,
            coreProfile,
            new ReadOnlyDictionary<AegisCustomizationSlot, string>(pieces));
    }

    private void EmitLoadoutChanged() =>
        EmitSignal(SignalName.LoadoutChanged, (int)CurrentArchetype, CompatiblePieceCount, CurrentMilestone);

    private static string ToSnakeCase(string value)
    {
        var result = new System.Text.StringBuilder(value.Length + 8);
        for (int index = 0; index < value.Length; index++)
        {
            char character = value[index];
            if (char.IsUpper(character) && index > 0)
                result.Append('_');
            result.Append(char.ToLowerInvariant(character));
        }

        return result.ToString();
    }
}
