using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace ConquerOfDarkness;

public sealed class WorldStateLedger
{
    private const string UserPath = "user://world_state_ledger.json";
    private const string TemplatePath = "res://Data/Save/world_state_ledger.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    [JsonPropertyName("save_timestamp_utc")]
    public DateTimeOffset SaveTimestampUtc { get; set; } = DateTimeOffset.UtcNow;

    [JsonPropertyName("world_metrics")]
    public WorldMetrics WorldMetrics { get; set; } = new();

    [JsonPropertyName("unlocked_continents")]
    public List<string> UnlockedContinents { get; set; } = new();

    [JsonPropertyName("active_breaches_collapsed_count")]
    public int ActiveBreachesCollapsedCount { get; set; }

    [JsonPropertyName("squad_roster")]
    public List<string> SquadRoster { get; set; } = new();

    [JsonPropertyName("permanently_locked_sub_breaches")]
    public List<string> PermanentlyLockedSubBreaches { get; set; } = new();

    [JsonPropertyName("resolved_sub_breaches")]
    public List<string> ResolvedSubBreaches { get; set; } = new();

    [JsonPropertyName("resolved_breaches")]
    public List<string> ResolvedBreaches { get; set; } = new();

    [JsonPropertyName("shelter_inventory")]
    public Dictionary<string, int> ShelterInventory { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static WorldStateLedger Load()
    {
        return LoadRecoverable(UserPath, TemplatePath);
    }

    internal static WorldStateLedger LoadRecoverable(string userPath, string templatePath)
    {
        string[] candidates = { userPath, $"{userPath}.bak" };
        List<string> failures = new();
        bool foundCandidate = false;

        foreach (string candidate in candidates)
        {
            if (!GodotFileAccess.FileExists(candidate))
                continue;
            foundCandidate = true;

            if (!TryReadLedger(candidate, out WorldStateLedger? ledger, out string error))
            {
                failures.Add($"{candidate}:{error}");
                continue;
            }

            if (candidate != userPath && !TryRestoreLedger(candidate, userPath, out string restoreError))
            {
                throw new IOException($"Could not restore world state from '{candidate}': {restoreError}");
            }

            GD.Print($"[WorldStateLedger] Loaded state from '{candidate}'.");
            return ledger!;
        }

        if (foundCandidate)
        {
            throw new InvalidDataException(
                $"No valid world state ledger candidate was found: {string.Join(" | ", failures)}");
        }

        if (!TryReadLedger(templatePath, out WorldStateLedger? template, out string templateError))
        {
            throw new InvalidDataException(
                $"World state template '{templatePath}' is invalid: {templateError}");
        }

        GD.Print($"[WorldStateLedger] Loaded state from '{templatePath}'.");
        return template!;
    }

    public void Validate()
    {
        if (SaveTimestampUtc.Offset != TimeSpan.Zero ||
            WorldMetrics is null ||
            UnlockedContinents is null ||
            SquadRoster is null ||
            PermanentlyLockedSubBreaches is null ||
            ResolvedSubBreaches is null ||
            ResolvedBreaches is null ||
            ShelterInventory is null ||
            ActiveBreachesCollapsedCount < 0 ||
            ContainsInvalidIds(UnlockedContinents) ||
            ContainsInvalidIds(SquadRoster) ||
            ContainsInvalidIds(PermanentlyLockedSubBreaches) ||
            ContainsInvalidIds(ResolvedSubBreaches) ||
            ContainsInvalidIds(ResolvedBreaches))
        {
            throw new InvalidDataException("World state ledger contains invalid root values.");
        }

        WorldMetrics.Validate();
        foreach ((string itemId, int quantity) in ShelterInventory)
        {
            if (string.IsNullOrWhiteSpace(itemId) || quantity < 0)
                throw new InvalidDataException("World state ledger has an invalid shelter inventory.");
        }

        var resolved = new HashSet<string>(ResolvedSubBreaches, StringComparer.OrdinalIgnoreCase);
        foreach (string lockedId in PermanentlyLockedSubBreaches)
        {
            if (!resolved.Contains(lockedId))
                throw new InvalidDataException(
                    $"Permanently locked sub-breach '{lockedId}' must also be recorded as resolved.");
        }
    }

    public bool TryPurchaseShelterProduction(
        string productId,
        TerrestrialShelterProfile shelter)
    {
        if (string.IsNullOrWhiteSpace(productId))
            throw new ArgumentException("Production product id cannot be empty.", nameof(productId));
        ArgumentNullException.ThrowIfNull(shelter);
        if (!shelter.ProductionFeesLootPoints.TryGetValue(productId, out int fee))
            throw new KeyNotFoundException($"Shelter does not produce '{productId}'.");
        if (WorldMetrics.TotalLootPoints < fee)
            return false;

        WorldMetrics.TotalLootPoints -= fee;
        ShelterInventory.TryGetValue(productId, out int currentQuantity);
        ShelterInventory[productId] = checked(currentQuantity + 1);
        return true;
    }

    public bool RecordSubBreachCollapse(DynamicSubBreach subBreach)
    {
        ArgumentNullException.ThrowIfNull(subBreach);
        if (ResolvedSubBreaches.Contains(subBreach.SubBreachId, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        ActiveBreachesCollapsedCount = checked(ActiveBreachesCollapsedCount + 1);
        ResolvedSubBreaches.Add(subBreach.SubBreachId);
        WorldMetrics.HqStability = Math.Max(
            0.0f,
            WorldMetrics.HqStability - subBreach.OnCollapsePenalty.HqStabilityLoss);
        if (subBreach.OnCollapsePenalty.PermanentlyLocked)
            PermanentlyLockedSubBreaches.Add(subBreach.SubBreachId);
        return true;
    }

    public bool RecordBreachContainment(string breachId)
    {
        if (string.IsNullOrWhiteSpace(breachId))
            throw new ArgumentException("Breach id cannot be empty.", nameof(breachId));
        if (ResolvedBreaches.Contains(breachId, StringComparer.OrdinalIgnoreCase))
            return false;

        ResolvedBreaches.Add(breachId);
        return true;
    }

    internal WorldStateLedger CreateCopy()
    {
        WorldStateLedger copy = JsonSerializer.Deserialize<WorldStateLedger>(
            JsonSerializer.Serialize(this, JsonOptions),
            JsonOptions)
            ?? throw new InvalidDataException("World state ledger could not be copied.");
        copy.Validate();
        return copy;
    }

    public void Save()
    {
        Validate();
        SaveTimestampUtc = DateTimeOffset.UtcNow;
        string temporaryPath = $"{UserPath}.tmp";
        string backupPath = $"{UserPath}.bak";
        try
        {
            WriteText(temporaryPath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            RemoveFile(temporaryPath);
            throw;
        }

        bool hadPrevious = GodotFileAccess.FileExists(UserPath);
        try
        {
            if (hadPrevious)
            {
                RemoveFile(backupPath);
                Rename(UserPath, backupPath);
            }
            Rename(temporaryPath, UserPath);
        }
        catch
        {
            if (hadPrevious && GodotFileAccess.FileExists(backupPath) &&
                !GodotFileAccess.FileExists(UserPath))
            {
                Rename(backupPath, UserPath);
            }

            RemoveFile(temporaryPath);
            throw;
        }

        GD.Print($"[WorldStateLedger] Saved state to '{UserPath}'.");
    }

    private static bool ContainsInvalidIds(List<string> ids)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string? id in ids)
        {
            if (string.IsNullOrWhiteSpace(id) || !seen.Add(id))
                return true;
        }

        return false;
    }

    private static void WriteText(string path, string text)
    {
        using GodotFileAccess? file = GodotFileAccess.Open(path, GodotFileAccess.ModeFlags.Write);
        if (file is null)
            throw new IOException($"Could not open '{path}' for writing: {GodotFileAccess.GetOpenError()}.");

        file.StoreString(text);
        file.Flush();
        if (file.GetError() != Error.Ok)
            throw new IOException($"Could not write '{path}': {file.GetError()}.");
    }

    private static bool TryReadLedger(
        string path,
        out WorldStateLedger? ledger,
        out string error)
    {
        ledger = null;
        using GodotFileAccess? file = GodotFileAccess.Open(path, GodotFileAccess.ModeFlags.Read);
        if (file is null)
        {
            error = $"Could not open for reading: {GodotFileAccess.GetOpenError()}.";
            return false;
        }

        try
        {
            ledger = JsonSerializer.Deserialize<WorldStateLedger>(file.GetAsText(), JsonOptions);
            if (ledger is null)
            {
                error = "Candidate was empty.";
                return false;
            }

            ledger.Validate();
            error = string.Empty;
            return true;
        }
        catch (JsonException exception)
        {
            error = $"Malformed JSON: {exception.Message}";
            return false;
        }
        catch (InvalidDataException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    private static bool TryRestoreLedger(string sourcePath, string userPath, out string error)
    {
        string temporaryPath = $"{userPath}.recovery.tmp";
        string corruptPath = $"{userPath}.corrupt.{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
        using (GodotFileAccess? source = GodotFileAccess.Open(sourcePath, GodotFileAccess.ModeFlags.Read))
        {
            if (source is null)
            {
                error = $"Could not read recovery source: {GodotFileAccess.GetOpenError()}.";
                return false;
            }

            try
            {
                WriteText(temporaryPath, source.GetAsText());
            }
            catch (IOException exception)
            {
                RemoveFile(temporaryPath);
                error = exception.Message;
                return false;
            }
        }

        bool hadPrimary = GodotFileAccess.FileExists(userPath);
        if (hadPrimary)
        {
            try
            {
                Rename(userPath, corruptPath);
            }
            catch (IOException exception)
            {
                RemoveFile(temporaryPath);
                error = exception.Message;
                return false;
            }
        }

        try
        {
            Rename(temporaryPath, userPath);
            error = string.Empty;
            return true;
        }
        catch (IOException exception)
        {
            RemoveFile(temporaryPath);
            if (hadPrimary)
            {
                try
                {
                    Rename(corruptPath, userPath);
                }
                catch (IOException rollbackException)
                {
                    error = $"{exception.Message}; rollback failed: {rollbackException.Message}";
                    return false;
                }
            }

            error = exception.Message;
            return false;
        }
    }

    private static void Rename(string source, string destination)
    {
        Error error = DirAccess.RenameAbsolute(
            ProjectSettings.GlobalizePath(source),
            ProjectSettings.GlobalizePath(destination));
        if (error != Error.Ok)
            throw new IOException($"Could not rename '{source}' to '{destination}': {error}.");
    }

    private static void RemoveFile(string path)
    {
        if (GodotFileAccess.FileExists(path) &&
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path)) != Error.Ok)
        {
            throw new IOException($"Could not remove '{path}'.");
        }
    }
}

public sealed class WorldMetrics
{
    [JsonPropertyName("order_vs_morality_balance")]
    public float OrderVsMoralityBalance { get; set; }

    [JsonPropertyName("hover_hq_mutiny_risk_percentage")]
    public float HoverHqMutinyRiskPercentage { get; set; }

    [JsonPropertyName("hq_stability")]
    public float HqStability { get; set; } = 100.0f;

    [JsonPropertyName("total_civilians_rescued_global")]
    public int TotalCiviliansRescuedGlobal { get; set; }

    [JsonPropertyName("total_loot_points")]
    public int TotalLootPoints { get; set; }

    internal void Validate()
    {
        if (!float.IsFinite(OrderVsMoralityBalance) ||
            OrderVsMoralityBalance is < -1.0f or > 1.0f ||
            !float.IsFinite(HoverHqMutinyRiskPercentage) ||
            HoverHqMutinyRiskPercentage is < 0.0f or > 100.0f ||
            !float.IsFinite(HqStability) || HqStability is < 0.0f or > 100.0f ||
            TotalCiviliansRescuedGlobal < 0 ||
            TotalLootPoints < 0)
        {
            throw new InvalidDataException("World metrics contain invalid values.");
        }
    }
}
