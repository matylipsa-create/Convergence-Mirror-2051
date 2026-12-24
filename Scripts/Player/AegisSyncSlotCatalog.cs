using System;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace Convergence.Player;

public readonly record struct AegisSyncSlotDefinition(
    int Index,
    string Id,
    string Label,
    FormState Form,
    float Height,
    float Speed,
    float Scale,
    float MobilityMultiplier,
    float DamageMultiplier,
    float ArmorMultiplier,
    float CompanionVisualScale,
    int PaletteSet,
    Color PalettePrimary,
    Color PaletteSecondary);

public readonly record struct AegisSyncSettings(
    float WindowSeconds,
    float PerfectWindowStartSeconds,
    float PerfectWindowEndSeconds,
    float AssistCooldownSeconds,
    float SlotCycleCooldownSeconds,
    float AssistRangeMeters,
    float AssistDamage,
    float AssistHitstopSeconds);

public static class AegisSyncSlotCatalog
{
    private const string CatalogPath = "res://Data/Aegis/aegis_sync_slots.json";
    private const int SlotCount = 3;
    private const int PaletteSetCount = 2;
    private static AegisSyncSlotDefinition[]? _slots;
    private static AegisSyncSettings _settings;

    public static AegisSyncSettings Settings
    {
        get
        {
            EnsureLoaded();
            return _settings;
        }
    }

    public static void EnsureLoaded()
    {
        if (_slots is not null)
            return;

        if (!GodotFileAccess.FileExists(CatalogPath))
            throw new FileNotFoundException($"Required AEGIS sync catalog was not found: '{CatalogPath}'.");

        using GodotFileAccess file = GodotFileAccess.Open(CatalogPath, GodotFileAccess.ModeFlags.Read)
            ?? throw new IOException($"Could not open AEGIS sync catalog '{CatalogPath}'.");
        SyncCatalogDocument document = JsonSerializer.Deserialize<SyncCatalogDocument>(
                file.GetAsText(),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException($"AEGIS sync catalog '{CatalogPath}' is empty.");
        ValidateSettings(document);

        if (document.PaletteSets is not { Length: PaletteSetCount } ||
            document.Slots is not { Length: SlotCount })
        {
            throw new InvalidDataException(
                $"AEGIS sync catalog must define exactly {SlotCount} slots and {PaletteSetCount} palette sets.");
        }

        var palettes = new PaletteSet[PaletteSetCount];
        for (int index = 0; index < palettes.Length; index++)
        {
            PaletteSetDocument palette = document.PaletteSets[index]
                ?? throw new InvalidDataException($"AEGIS palette set at index {index} is missing.");
            palettes[index] = new PaletteSet(
                ParseColor(palette.Primary),
                ParseColor(palette.Secondary));
        }

        var slots = new AegisSyncSlotDefinition[SlotCount];
        for (int index = 0; index < slots.Length; index++)
        {
            SlotDocument slot = document.Slots[index]
                ?? throw new InvalidDataException($"AEGIS sync slot at index {index} is missing.");
            if (slot.Index != index ||
                string.IsNullOrWhiteSpace(slot.Id) ||
                string.IsNullOrWhiteSpace(slot.Label) ||
                slot.PaletteSet < 0 ||
                slot.PaletteSet >= palettes.Length ||
                !IsFinitePositive(slot.Height) ||
                !IsFinitePositive(slot.Speed) ||
                !IsFinitePositive(slot.Scale) ||
                !IsFinitePositive(slot.MobilityMultiplier) ||
                !IsFinitePositive(slot.DamageMultiplier) ||
                !IsFinitePositive(slot.ArmorMultiplier) ||
                !IsFinitePositive(slot.CompanionVisualScale))
            {
                throw new InvalidDataException($"AEGIS sync slot at index {index} is invalid.");
            }

            PaletteSet palette = palettes[slot.PaletteSet];
            slots[index] = new AegisSyncSlotDefinition(
                index,
                slot.Id,
                slot.Label,
                (FormState)((int)FormState.AegisLight + index),
                slot.Height,
                slot.Speed,
                slot.Scale,
                slot.MobilityMultiplier,
                slot.DamageMultiplier,
                slot.ArmorMultiplier,
                slot.CompanionVisualScale,
                slot.PaletteSet,
                palette.Primary,
                palette.Secondary);
        }

        _settings = new AegisSyncSettings(
            document.SyncWindowSeconds,
            document.PerfectWindowStartSeconds,
            document.PerfectWindowEndSeconds,
            document.AssistCooldownSeconds,
            document.SlotCycleCooldownSeconds,
            document.AssistRangeMeters,
            document.AssistDamage,
            document.AssistHitstopSeconds);
        _slots = slots;
    }

    public static AegisSyncSlotDefinition GetSlot(int index)
    {
        EnsureLoaded();
        if ((uint)index >= SlotCount)
            throw new ArgumentOutOfRangeException(nameof(index));
        return _slots![index];
    }

    public static int GetSlotIndex(FormState form)
    {
        EnsureLoaded();
        int index = (int)form - (int)FormState.AegisLight;
        return (uint)index < SlotCount ? index : -1;
    }

    private static void ValidateSettings(SyncCatalogDocument document)
    {
        if (!IsFinitePositive(document.SyncWindowSeconds) ||
            !float.IsFinite(document.PerfectWindowStartSeconds) ||
            !float.IsFinite(document.PerfectWindowEndSeconds) ||
            document.PerfectWindowStartSeconds < 0.0f ||
            document.PerfectWindowEndSeconds <= document.PerfectWindowStartSeconds ||
            document.PerfectWindowEndSeconds > document.SyncWindowSeconds ||
            !IsFinitePositive(document.AssistCooldownSeconds) ||
            !IsFinitePositive(document.SlotCycleCooldownSeconds) ||
            !IsFinitePositive(document.AssistRangeMeters) ||
            !IsFinitePositive(document.AssistDamage) ||
            !float.IsFinite(document.AssistHitstopSeconds) ||
            document.AssistHitstopSeconds is < 0.01f or > 0.08f)
        {
            throw new InvalidDataException($"AEGIS sync catalog '{CatalogPath}' has invalid timing or assist values.");
        }
    }

    private static Color ParseColor(string? hex)
    {
        if (hex is null ||
            hex.Length != 7 ||
            hex[0] != '#' ||
            !uint.TryParse(
                hex.AsSpan(1),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out uint rgb))
        {
            throw new InvalidDataException($"AEGIS sync palette color '{hex}' must use #RRGGBB format.");
        }

        return new Color(
            ((rgb >> 16) & 0xFF) / 255.0f,
            ((rgb >> 8) & 0xFF) / 255.0f,
            (rgb & 0xFF) / 255.0f);
    }

    private static bool IsFinitePositive(float value) =>
        float.IsFinite(value) && value > 0.0f;

    private readonly record struct PaletteSet(Color Primary, Color Secondary);

    private sealed class SyncCatalogDocument
    {
        public float SyncWindowSeconds { get; set; }
        public float PerfectWindowStartSeconds { get; set; }
        public float PerfectWindowEndSeconds { get; set; }
        public float AssistCooldownSeconds { get; set; }
        public float SlotCycleCooldownSeconds { get; set; }
        public float AssistRangeMeters { get; set; }
        public float AssistDamage { get; set; }
        public float AssistHitstopSeconds { get; set; }
        public PaletteSetDocument[]? PaletteSets { get; set; }
        public SlotDocument[]? Slots { get; set; }
    }

    private sealed class PaletteSetDocument
    {
        public string? Primary { get; set; }
        public string? Secondary { get; set; }
    }

    private sealed class SlotDocument
    {
        public int Index { get; set; }
        public string? Id { get; set; }
        public string? Label { get; set; }
        public float Height { get; set; }
        public float Speed { get; set; }
        public float Scale { get; set; }
        public float MobilityMultiplier { get; set; }
        public float DamageMultiplier { get; set; }
        public float ArmorMultiplier { get; set; }
        public float CompanionVisualScale { get; set; }
        public int PaletteSet { get; set; }
    }
}
