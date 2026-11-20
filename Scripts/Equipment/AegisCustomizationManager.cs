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
    Unleashed,
    Frame,
    ArmorPlate
}

public enum AegisWeightClass
{
    Light,
    Medium,
    Heavy
}

public sealed record AegisPieceDefinition(
    string Id,
    string DisplayName,
    AegisCustomizationSlot Slot,
    AegisWeightClass WeightClass,
    float MassKg,
    float MobilityMultiplier,
    float DurabilityMultiplier,
    float ArmorRating,
    float WeaponDamageMultiplier,
    float WeaponCooldownSeconds,
    string PaletteColor);

public readonly record struct AegisLoadoutStats(
    float TotalMassKg,
    float MobilityMultiplier,
    float DurabilityMultiplier,
    float ArmorRating,
    float WeaponDamageMultiplier,
    float WeaponCooldownSeconds);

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
    private static readonly IReadOnlyDictionary<string, AegisPieceDefinition> PieceCatalog =
        BuildPieceCatalog();

    private readonly Dictionary<AegisCustomizationSlot, string> _equippedPieces = new();
    private readonly HashSet<string> _unlockedPieces = CreateDefaultUnlockedPieces();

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

    public static IReadOnlyCollection<string> ModularPieceIds { get; } =
        Array.AsReadOnly(new[]
        {
            "frame_light",
            "frame_medium",
            "frame_heavy",
            "plate_light",
            "plate_medium",
            "plate_heavy"
        });

    public static IReadOnlyCollection<AegisPieceDefinition> GetPieceDefinitions(AegisCustomizationSlot slot)
    {
        if (!Enum.IsDefined(slot))
            throw new ArgumentOutOfRangeException(nameof(slot));

        var definitions = new List<AegisPieceDefinition>();
        foreach (AegisPieceDefinition definition in PieceCatalog.Values)
        {
            if (definition.Slot == slot)
                definitions.Add(definition);
        }

        definitions.Sort((left, right) =>
        {
            int weight = left.WeightClass.CompareTo(right.WeightClass);
            return weight != 0
                ? weight
                : StringComparer.Ordinal.Compare(left.DisplayName, right.DisplayName);
        });
        return definitions.AsReadOnly();
    }

    public static AegisPieceDefinition GetPieceDefinition(string pieceId) =>
        PieceCatalog.TryGetValue(pieceId, out AegisPieceDefinition? definition)
            ? definition
            : throw new ArgumentOutOfRangeException(nameof(pieceId), pieceId, "Unknown A.E.G.I.S. piece.");

    public static AegisLoadoutStats CalculateLoadoutStats(
        IReadOnlyDictionary<AegisCustomizationSlot, string> equippedPieces,
        AegisArchetype archetype = AegisArchetype.Exodia)
    {
        ArgumentNullException.ThrowIfNull(equippedPieces);
        IReadOnlyDictionary<AegisCustomizationSlot, string> effectivePieces =
            GetEffectiveLoadout(equippedPieces, archetype);
        float totalMassKg = 0.0f;
        float armorRating = 0.0f;
        AegisPieceDefinition? frame = null;
        AegisPieceDefinition? plate = null;
        AegisPieceDefinition? shield = null;
        AegisPieceDefinition? weapon = null;

        foreach ((AegisCustomizationSlot slot, string pieceId) in effectivePieces)
        {
            if (!PieceCatalog.TryGetValue(pieceId, out AegisPieceDefinition? definition) ||
                definition.Slot != slot)
            {
                throw new InvalidOperationException(
                    $"A.E.G.I.S. loadout piece '{pieceId}' is invalid for slot '{slot}'.");
            }

            totalMassKg += definition.MassKg;
            armorRating += definition.ArmorRating;
            switch (slot)
            {
                case AegisCustomizationSlot.Frame:
                    frame = definition;
                    break;
                case AegisCustomizationSlot.ArmorPlate:
                    plate = definition;
                    break;
                case AegisCustomizationSlot.Shield:
                    shield = definition;
                    break;
                case AegisCustomizationSlot.Weapon:
                    weapon = definition;
                    break;
            }
        }

        if (frame is null || plate is null || weapon is null)
            throw new InvalidOperationException("The effective A.E.G.I.S. loadout is missing required equipment.");

        float massMobility = Mathf.Clamp(1.0f - (totalMassKg - 160.0f) * 0.0015f, 0.8f, 1.1f);
        float shieldDurability = shield is null ? 1.0f : 1.0f + shield.ArmorRating / 400.0f;
        return new AegisLoadoutStats(
            totalMassKg,
            frame.MobilityMultiplier * plate.MobilityMultiplier * massMobility,
            frame.DurabilityMultiplier * plate.DurabilityMultiplier * shieldDurability,
            armorRating,
            weapon.WeaponDamageMultiplier,
            weapon.WeaponCooldownSeconds);
    }

    public static Dictionary<AegisCustomizationSlot, string> GetEffectiveLoadout(
        IReadOnlyDictionary<AegisCustomizationSlot, string> equippedPieces,
        AegisArchetype archetype = AegisArchetype.Exodia)
    {
        ArgumentNullException.ThrowIfNull(equippedPieces);
        AegisSetDefinition set = GetSet(archetype);
        var effectivePieces = new Dictionary<AegisCustomizationSlot, string>(equippedPieces);
        foreach ((AegisCustomizationSlot slot, string pieceId) in set.Pieces)
        {
            if (!effectivePieces.ContainsKey(slot))
                effectivePieces.Add(slot, pieceId);
        }

        effectivePieces.TryAdd(AegisCustomizationSlot.Frame, "frame_medium");
        effectivePieces.TryAdd(AegisCustomizationSlot.ArmorPlate, "plate_medium");
        return effectivePieces;
    }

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
            !PieceCatalog.TryGetValue(pieceId, out AegisPieceDefinition? piece) ||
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
            foreach (string pieceId in GetSet(progress.AegisArchetype).Pieces.Values)
                unlockedPieces.Add(pieceId);
        }
        foreach (string pieceId in ModularPieceIds)
            unlockedPieces.Add(pieceId);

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
        foreach ((AegisCustomizationSlot slot, string pieceId) in GetEffectiveLoadout(
            equippedPieces,
            CurrentArchetype))
        {
            if (!unlockedPieces.Contains(pieceId))
                unlockedPieces.Add(pieceId);
            equippedPieces[slot] = pieceId;
        }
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

    private static IReadOnlyDictionary<string, AegisPieceDefinition> BuildPieceCatalog()
    {
        var catalog = new Dictionary<string, AegisPieceDefinition>(StringComparer.Ordinal);
        foreach (AegisSetDefinition set in Sets.Values)
        {
            foreach ((AegisCustomizationSlot slot, string pieceId) in set.Pieces)
            {
                if (!catalog.TryAdd(pieceId, CreateModuleDefinition(pieceId, set.Archetype, slot)))
                    throw new InvalidOperationException($"Duplicate A.E.G.I.S. piece id '{pieceId}'.");
            }
        }

        AddModularDefinition(catalog, "frame_light", "Light frame", AegisCustomizationSlot.Frame,
            AegisWeightClass.Light, 50.0f, 1.16f, 0.82f, 0.0f, "metal");
        AddModularDefinition(catalog, "frame_medium", "Medium frame", AegisCustomizationSlot.Frame,
            AegisWeightClass.Medium, 70.0f, 1.0f, 1.0f, 0.0f, "gray");
        AddModularDefinition(catalog, "frame_heavy", "Heavy frame", AegisCustomizationSlot.Frame,
            AegisWeightClass.Heavy, 104.0f, 0.78f, 1.34f, 0.0f, "metal");
        AddModularDefinition(catalog, "plate_light", "Light bio-ceramic plate", AegisCustomizationSlot.ArmorPlate,
            AegisWeightClass.Light, 8.0f, 1.08f, 0.9f, 20.0f, "flesh");
        AddModularDefinition(catalog, "plate_medium", "Medium reactive plate", AegisCustomizationSlot.ArmorPlate,
            AegisWeightClass.Medium, 20.0f, 1.0f, 1.08f, 48.0f, "gray");
        AddModularDefinition(catalog, "plate_heavy", "Heavy layered plate", AegisCustomizationSlot.ArmorPlate,
            AegisWeightClass.Heavy, 38.0f, 0.82f, 1.4f, 88.0f, "metal");
        return new ReadOnlyDictionary<string, AegisPieceDefinition>(catalog);
    }

    private static void AddModularDefinition(
        Dictionary<string, AegisPieceDefinition> catalog,
        string id,
        string displayName,
        AegisCustomizationSlot slot,
        AegisWeightClass weightClass,
        float massKg,
        float mobilityMultiplier,
        float durabilityMultiplier,
        float armorRating,
        string paletteColor)
    {
        catalog.Add(id, new AegisPieceDefinition(
            id, displayName, slot, weightClass, massKg, mobilityMultiplier,
            durabilityMultiplier, armorRating, 1.0f, 0.0f, paletteColor));
    }

    private static AegisPieceDefinition CreateModuleDefinition(
        string pieceId,
        AegisArchetype archetype,
        AegisCustomizationSlot slot)
    {
        AegisWeightClass weightClass = slot switch
        {
            AegisCustomizationSlot.Arms or AegisCustomizationSlot.Core => AegisWeightClass.Light,
            AegisCustomizationSlot.Torso or AegisCustomizationSlot.Legs => AegisWeightClass.Medium,
            AegisCustomizationSlot.Weapon when archetype is AegisArchetype.Nightmare or AegisArchetype.Reverso =>
                AegisWeightClass.Light,
            AegisCustomizationSlot.Weapon when archetype is AegisArchetype.Breeders or
                AegisArchetype.Omnios or AegisArchetype.DarkAeon => AegisWeightClass.Heavy,
            AegisCustomizationSlot.Weapon => AegisWeightClass.Medium,
            AegisCustomizationSlot.Shield when archetype is AegisArchetype.Breeders or
                AegisArchetype.Reaper or AegisArchetype.DarkAeon => AegisWeightClass.Heavy,
            AegisCustomizationSlot.Shield => AegisWeightClass.Medium,
            AegisCustomizationSlot.Unleashed => AegisWeightClass.Heavy,
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "Unknown A.E.G.I.S. slot.")
        };
        float massKg = slot switch
        {
            AegisCustomizationSlot.Arms => 12.0f,
            AegisCustomizationSlot.Torso => 26.0f,
            AegisCustomizationSlot.Legs => 20.0f,
            AegisCustomizationSlot.Core => 8.0f,
            AegisCustomizationSlot.Weapon => weightClass switch
            {
                AegisWeightClass.Light => 10.0f,
                AegisWeightClass.Medium => 18.0f,
                _ => 30.0f
            },
            AegisCustomizationSlot.Shield => weightClass == AegisWeightClass.Heavy ? 28.0f : 16.0f,
            AegisCustomizationSlot.Unleashed => 12.0f,
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "Unknown A.E.G.I.S. slot.")
        };
        float weaponDamage = slot == AegisCustomizationSlot.Weapon
            ? weightClass switch
            {
                AegisWeightClass.Light => 0.78f,
                AegisWeightClass.Medium => 1.0f,
                _ => 1.55f
            }
            : 1.0f;
        float weaponCooldown = slot == AegisCustomizationSlot.Weapon
            ? weightClass switch
            {
                AegisWeightClass.Light => 0.38f,
                AegisWeightClass.Medium => 0.62f,
                _ => 1.05f
            }
            : 0.0f;
        float armorRating = slot == AegisCustomizationSlot.Shield
            ? weightClass == AegisWeightClass.Heavy ? 36.0f : 20.0f
            : 0.0f;
        string paletteColor = slot switch
        {
            AegisCustomizationSlot.Core => "tech_cyan",
            AegisCustomizationSlot.Arms or AegisCustomizationSlot.Torso or
                AegisCustomizationSlot.Shield => "metal",
            AegisCustomizationSlot.Legs => "gray",
            AegisCustomizationSlot.Weapon => "ink",
            AegisCustomizationSlot.Unleashed => "flesh",
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "Unknown A.E.G.I.S. slot.")
        };
        return new AegisPieceDefinition(
            pieceId,
            pieceId.Replace('_', ' '),
            slot,
            weightClass,
            massKg,
            1.0f,
            1.0f,
            armorRating,
            weaponDamage,
            weaponCooldown,
            paletteColor);
    }

    private static HashSet<string> CreateDefaultUnlockedPieces()
    {
        var unlocked = new HashSet<string>(
            GetSet(AegisArchetype.Exodia).Pieces.Values,
            StringComparer.Ordinal);
        unlocked.UnionWith(ModularPieceIds);
        return unlocked;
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
