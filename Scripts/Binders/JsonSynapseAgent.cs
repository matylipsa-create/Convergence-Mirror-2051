using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using ConquerOfDarkness;
using Convergence.Core;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.Binders;

public enum JsonSynapseBranch : byte
{
    None,
    C,
    D,
    F
}

public enum JsonSynapseRule : byte
{
    None,
    JsonPayloadValidation,
    BackupSchemaRecovery,
    OfflineQueueRetry,
    OfflineFirstPersistence,
    BiasDominanceTieBreak
}

public readonly record struct JsonSynapseBiasSnapshot(
    long BranchCA,
    long BranchCB,
    long BranchDA,
    long BranchDB,
    long BranchFA,
    long BranchFB);

public readonly record struct JsonSynapseDecision(
    bool IsJsonPayloadValid,
    bool IsSchemaCompatible,
    bool IsBackupRecoveryRequired,
    bool IsOfflineQueuePending,
    bool IsBiasThresholdMet,
    JsonSynapseBranch SelectedBranch,
    JsonSynapseRule AppliedRule,
    JsonSynapseBranch BiasWinner,
    double BiasShare,
    double BiasMargin);

public static class JsonSynapseRules
{
    public const double BiasThreshold = 0.60;
    public const int MaximumPayloadCharacters = 1_048_576;
    public const int MaximumPayloadDepth = 32;
    public const int MaximumContentJsonCharacters = 262_144;
    public const int MaximumContentJsonDepth = 24;

    public static bool TryValidateContentJson(string? json, out string error)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "content_json_empty";
            return false;
        }
        if (json.Length > MaximumContentJsonCharacters)
        {
            error = "content_json_too_large";
            return false;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(
                json,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = MaximumContentJsonDepth
                });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                error = "content_json_root_not_object";
                return false;
            }
        }
        catch (JsonException)
        {
            error = "content_json_malformed";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static JsonSynapseDecision Evaluate(
        bool isJsonPayloadValid,
        bool isSchemaCompatible,
        bool isBackupRecoveryRequired,
        bool isOfflineQueuePending,
        in JsonSynapseBiasSnapshot bias)
    {
        ValidateBias(bias);
        BiasScore winner = default;
        SelectGreaterMargin(
            GetBias(bias.BranchCA, bias.BranchCB, JsonSynapseBranch.C),
            ref winner);
        SelectGreaterMargin(
            GetBias(bias.BranchDA, bias.BranchDB, JsonSynapseBranch.D),
            ref winner);
        SelectGreaterMargin(
            GetBias(bias.BranchFA, bias.BranchFB, JsonSynapseBranch.F),
            ref winner);

        JsonSynapseBranch branch;
        JsonSynapseRule rule;
        if (isBackupRecoveryRequired || !isSchemaCompatible)
        {
            branch = JsonSynapseBranch.D;
            rule = JsonSynapseRule.BackupSchemaRecovery;
        }
        else if (!isJsonPayloadValid)
        {
            branch = JsonSynapseBranch.F;
            rule = JsonSynapseRule.JsonPayloadValidation;
        }
        else if (isOfflineQueuePending)
        {
            branch = JsonSynapseBranch.C;
            rule = JsonSynapseRule.OfflineQueueRetry;
        }
        else if (winner.IsQualified)
        {
            branch = winner.Branch;
            rule = JsonSynapseRule.BiasDominanceTieBreak;
        }
        else
        {
            branch = JsonSynapseBranch.C;
            rule = JsonSynapseRule.OfflineFirstPersistence;
        }

        return new JsonSynapseDecision(
            isJsonPayloadValid,
            isSchemaCompatible,
            isBackupRecoveryRequired,
            isOfflineQueuePending,
            winner.IsQualified,
            branch,
            rule,
            winner.IsQualified ? winner.Branch : JsonSynapseBranch.None,
            winner.IsQualified ? winner.Share : 0.0,
            winner.IsQualified ? winner.Margin : double.NegativeInfinity);
    }

    public static bool TryValidatePayloadJson(string? json, out string error)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "payload_empty";
            return false;
        }
        if (json.Length > MaximumPayloadCharacters)
        {
            error = "payload_too_large";
            return false;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(
                json,
                new JsonDocumentOptions
                {
                    AllowTrailingCommas = false,
                    CommentHandling = JsonCommentHandling.Disallow,
                    MaxDepth = MaximumPayloadDepth
                });
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "payload_root_not_object";
                return false;
            }

            if (!TryGetProperty(root, "schemaVersion", out JsonElement schemaVersion) ||
                schemaVersion.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(schemaVersion.GetString()))
            {
                error = "schema_version_missing";
                return false;
            }
            if (!TryGetProperty(root, "playerName", out JsonElement playerName) ||
                playerName.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(playerName.GetString()))
            {
                error = "player_name_missing";
                return false;
            }
            if (!TryGetProperty(root, "checksum", out JsonElement checksum) ||
                checksum.ValueKind != JsonValueKind.String)
            {
                error = "checksum_missing";
                return false;
            }
            if (!TryGetProperty(root, "completedMissions", out JsonElement completedMissions) ||
                completedMissions.ValueKind != JsonValueKind.Number ||
                !completedMissions.TryGetInt32(out int completed) ||
                completed < 0)
            {
                error = "completed_missions_invalid";
                return false;
            }
            if (!TryGetProperty(root, "totalCurrency", out JsonElement totalCurrency) ||
                totalCurrency.ValueKind != JsonValueKind.Number ||
                !totalCurrency.TryGetInt32(out int currency) ||
                currency < 0)
            {
                error = "total_currency_invalid";
                return false;
            }
            if (!TryGetProperty(root, "masterVolume", out JsonElement masterVolume) ||
                masterVolume.ValueKind != JsonValueKind.Number ||
                !masterVolume.TryGetSingle(out float volume) ||
                !float.IsFinite(volume) ||
                volume is < 0.0f or > 1.0f)
            {
                error = "master_volume_invalid";
                return false;
            }
        }
        catch (JsonException)
        {
            error = "payload_malformed";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryGetProperty(
        JsonElement element,
        string propertyName,
        out JsonElement propertyValue)
    {
        foreach (JsonProperty property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, propertyName, StringComparison.OrdinalIgnoreCase))
            {
                propertyValue = property.Value;
                return true;
            }
        }

        propertyValue = default;
        return false;
    }

    private static BiasScore GetBias(long a, long b, JsonSynapseBranch branch)
    {
        double total = (double)a + b;
        if (total == 0.0)
            return default;

        double share = a / total;
        double margin = share - BiasThreshold;
        return new BiasScore(branch, share, margin, margin >= 0.0);
    }

    private static void SelectGreaterMargin(BiasScore candidate, ref BiasScore winner)
    {
        if (candidate.IsQualified &&
            (!winner.IsQualified || candidate.Margin > winner.Margin))
        {
            winner = candidate;
        }
    }

    private static void ValidateBias(in JsonSynapseBiasSnapshot bias)
    {
        if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
            bias.BranchDA < 0 || bias.BranchDB < 0 ||
            bias.BranchFA < 0 || bias.BranchFB < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bias));
        }
    }

    private readonly record struct BiasScore(
        JsonSynapseBranch Branch,
        double Share,
        double Margin,
        bool IsQualified);
}

public partial class JsonSynapseAgent : Node, ISynapseAgent
{
    public const int OfflineQueueCapacity = 16;

    private static readonly JsonSerializerOptions SaveJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly JsonSerializerOptions DecisionJsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _offlineQueueGate = new();
    private readonly int[] _offlineSaveSlots = new int[OfflineQueueCapacity];
    private SaveManager? _saveManager;
    private int _queueReadIndex;
    private int _queueWriteIndex;
    private int _queuedCount;
    private int _isSaving;
    private long _branchCA;
    private long _branchCB;
    private long _branchDA;
    private long _branchDB;
    private long _branchFA;
    private long _branchFB;

    public string AgentName => "Json_Persistence_Synapse";
    public AgentBias Bias => AgentBias.Performance;
    public bool IsActive { get; set; } = true;
    public bool IsSaving => Volatile.Read(ref _isSaving) != 0;
    public int PendingOfflineSaveCount
    {
        get
        {
            lock (_offlineQueueGate)
                return _queuedCount;
        }
    }

    public bool IsJsonPayloadValid { get; private set; } = true;
    public bool IsSchemaCompatible { get; private set; } = true;
    public bool IsBackupRecoveryRequired { get; private set; }
    public bool IsOfflineQueuePending { get; private set; }
    public bool IsBiasThresholdMet => CurrentDecision.IsBiasThresholdMet;
    public string LastValidationError { get; private set; } = string.Empty;
    public string LastQueueError { get; private set; } = string.Empty;
    public JsonSynapseDecision CurrentDecision { get; private set; }

    public static bool TryValidateContentJson(string? json, out string error) =>
        JsonSynapseRules.TryValidateContentJson(json, out error);

    public void InitializeSynapse()
    {
        _saveManager = GetTree().Root.GetNodeOrNull<SaveManager>("SaveManager")
            ?? throw new InvalidOperationException("The SaveManager autoload is unavailable.");
        IsSchemaCompatible = SaveSchema.IsCompatible(_saveManager.CurrentData.SchemaVersion);
        ReevaluateDecision();
        GD.Print($"[{AgentName}] Inicializado. Persistencia local offline-first lista.");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
    }

    public async Task<bool> SaveAsync(int slot = 1)
    {
        if (!IsActive)
            return false;
        if (slot <= 0)
        {
            SaveManager invalidSlotManager = _saveManager
                ?? throw new InvalidOperationException("The persistence agent is not initialized.");
            return await invalidSlotManager.SaveGameAsync(slot);
        }
        if (Interlocked.CompareExchange(ref _isSaving, 1, 0) != 0)
        {
            QueueOfflineSave(slot);
            return false;
        }

        try
        {
            SaveManager saveManager = _saveManager
                ?? throw new InvalidOperationException("The persistence agent is not initialized.");
            GameSaveData currentData = saveManager.CurrentData;
            IsSchemaCompatible = SaveSchema.IsCompatible(currentData.SchemaVersion);
            IsBackupRecoveryRequired = false;
            if (!SaveManager.TryValidateData(currentData, out string dataValidationError))
            {
                IsJsonPayloadValid = false;
                LastValidationError = dataValidationError;
                RecordBiasSample(JsonSynapseBranch.F, favorsA: false);
                bool rejectedSaveResult = await saveManager.SaveGameAsync(slot);
                if (!rejectedSaveResult)
                    QueueOfflineSave(slot);
                UpdateQueueState();
                ReevaluateDecision();
                PublishDecision();
                return rejectedSaveResult;
            }

            string payload = JsonSerializer.Serialize(saveManager.CurrentData, SaveJsonOptions);
            IsJsonPayloadValid = JsonSynapseRules.TryValidatePayloadJson(
                payload,
                out string validationError);
            LastValidationError = validationError;
            RecordBiasSample(JsonSynapseBranch.F, IsJsonPayloadValid);
            if (!IsJsonPayloadValid)
            {
                GD.PushError($"[{AgentName}] Save payload validation failed: {LastValidationError}");
                ReevaluateDecision();
                PublishDecision();
                return false;
            }

            await DrainOfflineQueueAsync(saveManager);
            bool saved = await saveManager.SaveGameAsync(slot);
            RecordBiasSample(JsonSynapseBranch.C, saved);
            if (saved)
            {
                RemoveQueuedSlot(slot);
                await DrainOfflineQueueAsync(saveManager);
            }
            else
                QueueOfflineSave(slot);

            IsSchemaCompatible = SaveSchema.IsCompatible(saveManager.CurrentData.SchemaVersion);
            UpdateQueueState();
            ReevaluateDecision();
            PublishDecision();
            if (saved)
                GD.Print($"[{AgentName}] Partida guardada localmente en el slot {slot}.");
            return saved;
        }
        finally
        {
            Interlocked.Exchange(ref _isSaving, 0);
        }
    }

    public async Task<bool> LoadAsync(int slot = 1)
    {
        if (!IsActive)
            return false;
        if (Interlocked.CompareExchange(ref _isSaving, 1, 0) != 0)
            return false;

        try
        {
            SaveManager saveManager = _saveManager
                ?? throw new InvalidOperationException("The persistence agent is not initialized.");
            bool slotExisted = saveManager.SlotExists(slot);
            bool loaded = await saveManager.LoadGameAsync(slot);
            IsJsonPayloadValid = !slotExisted || loaded;
            IsSchemaCompatible = !slotExisted ||
                loaded && SaveSchema.IsCompatible(saveManager.CurrentData.SchemaVersion);
            IsBackupRecoveryRequired = saveManager.WasLastLoadRecoveredFromBackup ||
                slotExisted && !loaded;
            LastValidationError = saveManager.WasLastLoadRecoveredFromBackup
                ? "primary_recovered_from_backup"
                : IsJsonPayloadValid ? string.Empty : "stored_payload_rejected";
            RecordBiasSample(JsonSynapseBranch.D, IsBackupRecoveryRequired);
            RecordBiasSample(JsonSynapseBranch.F, IsJsonPayloadValid);
            UpdateQueueState();
            ReevaluateDecision();
            PublishDecision();
            return loaded;
        }
        finally
        {
            Interlocked.Exchange(ref _isSaving, 0);
        }
    }

    public async Task<int> RetryOfflineQueueAsync()
    {
        if (!IsActive || Interlocked.CompareExchange(ref _isSaving, 1, 0) != 0)
            return 0;

        try
        {
            SaveManager saveManager = _saveManager
                ?? throw new InvalidOperationException("The persistence agent is not initialized.");
            string payload = JsonSerializer.Serialize(saveManager.CurrentData, SaveJsonOptions);
            IsJsonPayloadValid = JsonSynapseRules.TryValidatePayloadJson(
                payload,
                out string validationError);
            LastValidationError = validationError;
            IsSchemaCompatible = SaveSchema.IsCompatible(saveManager.CurrentData.SchemaVersion);
            if (!IsJsonPayloadValid)
            {
                GD.PushError($"[{AgentName}] Offline retry validation failed: {LastValidationError}");
                ReevaluateDecision();
                PublishDecision();
                return 0;
            }

            int savedCount = await DrainOfflineQueueAsync(saveManager);
            UpdateQueueState();
            ReevaluateDecision();
            PublishDecision();
            return savedCount;
        }
        finally
        {
            Interlocked.Exchange(ref _isSaving, 0);
        }
    }

    public bool QueueOfflineSave(int slot)
    {
        if (slot <= 0)
            throw new ArgumentOutOfRangeException(nameof(slot));

        lock (_offlineQueueGate)
        {
            for (int offset = 0; offset < _queuedCount; offset++)
            {
                int index = (_queueReadIndex + offset) % OfflineQueueCapacity;
                if (_offlineSaveSlots[index] == slot)
                {
                    LastQueueError = string.Empty;
                    UpdateQueueState();
                    ReevaluateDecision();
                    return true;
                }
            }

            if (_queuedCount == OfflineQueueCapacity)
            {
                LastQueueError = "offline_save_queue_full";
                UpdateQueueState();
                ReevaluateDecision();
                return false;
            }

            _offlineSaveSlots[_queueWriteIndex] = slot;
            _queueWriteIndex = (_queueWriteIndex + 1) % OfflineQueueCapacity;
            _queuedCount++;
            LastQueueError = string.Empty;
            UpdateQueueState();
            ReevaluateDecision();
            return true;
        }
    }

    public void RecordBiasSample(JsonSynapseBranch branch, bool favorsA)
    {
        switch (branch)
        {
            case JsonSynapseBranch.C:
                IncrementBias(ref _branchCA, ref _branchCB, favorsA);
                break;
            case JsonSynapseBranch.D:
                IncrementBias(ref _branchDA, ref _branchDB, favorsA);
                break;
            case JsonSynapseBranch.F:
                IncrementBias(ref _branchFA, ref _branchFB, favorsA);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(branch));
        }

        ReevaluateDecision();
    }

    public void ShutdownSynapse()
    {
        _saveManager = null;
    }

    private async Task<int> DrainOfflineQueueAsync(SaveManager saveManager)
    {
        int savedCount = 0;
        int remainingAttempts = PendingOfflineSaveCount;
        while (remainingAttempts-- > 0 && TryDequeueOfflineSave(out int slot))
        {
            bool saved = await saveManager.SaveGameAsync(slot);
            RecordBiasSample(JsonSynapseBranch.C, saved);
            if (!saved)
            {
                QueueOfflineSave(slot);
                break;
            }

            savedCount++;
        }

        return savedCount;
    }

    private bool TryDequeueOfflineSave(out int slot)
    {
        lock (_offlineQueueGate)
        {
            if (_queuedCount == 0)
            {
                slot = 0;
                UpdateQueueState();
                return false;
            }

            slot = _offlineSaveSlots[_queueReadIndex];
            _offlineSaveSlots[_queueReadIndex] = 0;
            _queueReadIndex = (_queueReadIndex + 1) % OfflineQueueCapacity;
            _queuedCount--;
            LastQueueError = string.Empty;
            UpdateQueueState();
            return true;
        }
    }

    private void RemoveQueuedSlot(int slot)
    {
        lock (_offlineQueueGate)
        {
            int originalCount = _queuedCount;
            for (int offset = 0; offset < originalCount; offset++)
            {
                int current = _offlineSaveSlots[_queueReadIndex];
                _offlineSaveSlots[_queueReadIndex] = 0;
                _queueReadIndex = (_queueReadIndex + 1) % OfflineQueueCapacity;
                _queuedCount--;
                if (current != slot)
                {
                    _offlineSaveSlots[_queueWriteIndex] = current;
                    _queueWriteIndex = (_queueWriteIndex + 1) % OfflineQueueCapacity;
                    _queuedCount++;
                }
            }

            UpdateQueueState();
        }
    }

    private void UpdateQueueState()
    {
        IsOfflineQueuePending = PendingOfflineSaveCount > 0;
    }

    private void ReevaluateDecision()
    {
        CurrentDecision = JsonSynapseRules.Evaluate(
            IsJsonPayloadValid,
            IsSchemaCompatible,
            IsBackupRecoveryRequired,
            IsOfflineQueuePending,
            new JsonSynapseBiasSnapshot(
                _branchCA,
                _branchCB,
                _branchDA,
                _branchDB,
                _branchFA,
                _branchFB));
    }

    private void PublishDecision()
    {
        Orchestrator? orchestrator = Orchestrator.Instance;
        if (orchestrator is null || !GodotObject.IsInstanceValid(orchestrator))
            return;

        string json = JsonSerializer.Serialize(CurrentDecision, DecisionJsonOptions);
        orchestrator.RaiseGameEvent(
            new StringName("persistence.json_synapse_decision"),
            json);
    }

    private static void IncrementBias(ref long a, ref long b, bool favorsA)
    {
        ref long counter = ref (favorsA ? ref a : ref b);
        if (counter < long.MaxValue)
            counter++;
    }
}
