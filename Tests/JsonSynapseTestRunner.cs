using System;
using System.Threading.Tasks;
using Convergence.Binders;
using Convergence.Core;
using Godot;
using Sinerys.Core.Persistence;

namespace ConquerOfDarkness.Tests;

public partial class JsonSynapseTestRunner : Node
{
    private const string ValidPayload =
        "{\"schemaVersion\":\"1.3.0\",\"playerName\":\"Operator\",\"checksum\":\"\"," +
        "\"completedMissions\":0,\"totalCurrency\":0,\"masterVolume\":1.0}";

    public override void _Ready()
    {
        Callable.From(StartTests).CallDeferred();
    }

    private async void StartTests()
    {
        try
        {
            TestPayloadValidation();
            TestDecisionFlagsAndRules();
            TestBiasThresholdAndBranches();
            TestTieBreakOrder();
            TestOfflineQueueBoundsAndDeduplication();
            await TestBackupRecoveryAsync();
            GD.Print("JSON_SYNAPSE_TEST_RESULT=PASS");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"JSON_SYNAPSE_TEST_RESULT=FAIL {exception.Message}");
            GetTree().Quit(1);
        }
    }

    private async Task TestBackupRecoveryAsync()
    {
        SaveManager saveManager = GetNode<SaveManager>("/root/SaveManager");
        JsonSynapseAgent agent = AIOrchestrator.Instance?.JsonPersistence
            ?? throw new InvalidOperationException("JSON Synapse was not registered.");
        int slot = 30_000 + (int)(OS.GetProcessId() % 10_000) * 10 + 9;
        try
        {
            saveManager.DeleteSlot(slot);
            saveManager.ResetInMemory();
            saveManager.CurrentData.TotalCurrency = 100;
            Assert(await saveManager.SaveGameAsync(slot), "Initial recovery test save failed.");

            saveManager.CurrentData.TotalCurrency = 250;
            Assert(await saveManager.SaveGameAsync(slot), "Recovery test backup was not created.");

            using (FileAccess? damagedSave = FileAccess.Open(
                $"user://savegame_slot_{slot}.json",
                FileAccess.ModeFlags.Write))
            {
                if (damagedSave is null)
                    throw new InvalidOperationException("Could not corrupt the test save slot.");

                damagedSave.StoreString("{ malformed-json");
                damagedSave.Flush();
                Assert(damagedSave.GetError() == Error.Ok, "Could not write the damaged test payload.");
            }

            Assert(await agent.LoadAsync(slot), "The agent did not restore the valid backup.");
            Assert(agent.IsBackupRecoveryRequired, "Backup recovery must be reported by the agent.");
            Assert(saveManager.WasLastLoadRecoveredFromBackup,
                "SaveManager must report that the .bak file was restored.");
            Assert(saveManager.CurrentData.TotalCurrency == 100,
                "Backup recovery did not restore the previous valid save.");
            Assert(saveManager.SlotExists(slot), "The recovered save was not restored to its slot.");
        }
        finally
        {
            saveManager.DeleteSlot(slot);
            RemoveCorruptBackupsForSlot(slot);
        }
    }

    private static void TestPayloadValidation()
    {
        Assert(
            JsonSynapseRules.TryValidatePayloadJson(ValidPayload, out string validError) &&
                validError.Length == 0,
            "A valid save payload must pass JSON shape validation.");
        Assert(
            !JsonSynapseRules.TryValidatePayloadJson("{ malformed", out string malformedError) &&
                malformedError == "payload_malformed",
            "Malformed JSON must be rejected with a stable reason.");
        Assert(
            !JsonSynapseRules.TryValidatePayloadJson("[]", out string rootError) &&
                rootError == "payload_root_not_object",
            "A non-object JSON root must be rejected.");
        Assert(
            !JsonSynapseRules.TryValidatePayloadJson(
                "{\"schemaVersion\":\"1.3.0\",\"playerName\":\"Operator\"}",
                out string missingError) &&
                missingError == "checksum_missing",
            "Missing required save fields must be rejected.");
        Assert(
            !JsonSynapseRules.TryValidatePayloadJson(null, out string emptyError) &&
                emptyError == "payload_empty",
            "A missing JSON document must be rejected explicitly.");
    }

    private static void TestDecisionFlagsAndRules()
    {
        JsonSynapseDecision validationFallback = Evaluate(
            false, true, false, false, default);
        Assert(!validationFallback.IsJsonPayloadValid, "Invalid JSON must set the validation boolean.");
        Assert(validationFallback.IsSchemaCompatible, "Schema status must remain independent of JSON syntax.");
        Assert(!validationFallback.IsBackupRecoveryRequired, "No backup requirement was requested.");
        Assert(!validationFallback.IsOfflineQueuePending, "The queue is empty.");
        Assert(!validationFallback.IsBiasThresholdMet, "No bias samples must not meet threshold.");
        Assert(validationFallback.SelectedBranch == JsonSynapseBranch.F,
            "Invalid JSON must select fallback branch F.");
        Assert(validationFallback.AppliedRule == JsonSynapseRule.JsonPayloadValidation,
            "Invalid JSON must report the validation rule.");

        JsonSynapseDecision backupRecovery = Evaluate(
            false, false, true, false, default);
        Assert(backupRecovery.IsBackupRecoveryRequired, "Backup recovery state must be exposed.");
        Assert(backupRecovery.SelectedBranch == JsonSynapseBranch.D,
            "Backup/schema recovery must select branch D.");
        Assert(backupRecovery.AppliedRule == JsonSynapseRule.BackupSchemaRecovery,
            "Backup recovery must report its rule.");

        JsonSynapseDecision pendingQueue = Evaluate(
            true, true, false, true, default);
        Assert(pendingQueue.IsOfflineQueuePending, "Pending local saves must set the queue boolean.");
        Assert(pendingQueue.SelectedBranch == JsonSynapseBranch.C,
            "Pending offline saves must select branch C.");
        Assert(pendingQueue.AppliedRule == JsonSynapseRule.OfflineQueueRetry,
            "Pending offline saves must report the retry rule.");

        JsonSynapseDecision localWrite = Evaluate(
            true, true, false, false, default);
        Assert(localWrite.SelectedBranch == JsonSynapseBranch.C,
            "The default persistence path must remain local and offline-first.");
        Assert(localWrite.AppliedRule == JsonSynapseRule.OfflineFirstPersistence,
            "The local persistence rule must be reported.");
    }

    private static void TestBiasThresholdAndBranches()
    {
        JsonSynapseDecision cBranch = Evaluate(
            true, true, false, false,
            new JsonSynapseBiasSnapshot(3, 2, 0, 0, 0, 0));
        Assert(cBranch.IsBiasThresholdMet, "A/(A+B) exactly 60% must qualify.");
        Assert(cBranch.SelectedBranch == JsonSynapseBranch.C, "Dominant C bias must select branch C.");

        JsonSynapseDecision dBranch = Evaluate(
            true, true, false, false,
            new JsonSynapseBiasSnapshot(0, 0, 3, 2, 0, 0));
        Assert(dBranch.IsBiasThresholdMet, "Dominant D bias must qualify.");
        Assert(dBranch.SelectedBranch == JsonSynapseBranch.D, "Dominant D bias must select branch D.");

        JsonSynapseDecision fBranch = Evaluate(
            true, true, false, false,
            new JsonSynapseBiasSnapshot(0, 0, 0, 0, 3, 2));
        Assert(fBranch.IsBiasThresholdMet, "Dominant F bias must qualify.");
        Assert(fBranch.SelectedBranch == JsonSynapseBranch.F, "Dominant F bias must select branch F.");

        JsonSynapseDecision belowThreshold = Evaluate(
            true, true, false, false,
            new JsonSynapseBiasSnapshot(59, 41, 0, 0, 0, 0));
        Assert(!belowThreshold.IsBiasThresholdMet, "A 59% share must remain below threshold.");
        Assert(double.IsNegativeInfinity(belowThreshold.BiasMargin),
            "Unqualified bias must not report a misleading margin.");
    }

    private static void TestTieBreakOrder()
    {
        JsonSynapseDecision cWins = Evaluate(
            true, true, false, false,
            new JsonSynapseBiasSnapshot(
                BranchCA: 3, BranchCB: 2,
                BranchDA: 6, BranchDB: 4,
                BranchFA: 9, BranchFB: 6));
        Assert(cWins.SelectedBranch == JsonSynapseBranch.C,
            "Equal qualified margins must prefer C over D and F.");
        Assert(cWins.BiasWinner == JsonSynapseBranch.C, "C must be reported as the tie-break winner.");
        Assert(cWins.AppliedRule == JsonSynapseRule.BiasDominanceTieBreak,
            "Bias selection must report the margin tie-break rule.");

        JsonSynapseDecision dWins = Evaluate(
            true, true, false, false,
            new JsonSynapseBiasSnapshot(
                BranchCA: 0, BranchCB: 1,
                BranchDA: 3, BranchDB: 2,
                BranchFA: 6, BranchFB: 4));
        Assert(dWins.SelectedBranch == JsonSynapseBranch.D, "Equal D/F margins must prefer D.");
    }

    private static void TestOfflineQueueBoundsAndDeduplication()
    {
        var agent = new JsonSynapseAgent();
        try
        {
            Assert(agent.QueueOfflineSave(10), "The first offline save request must be queued.");
            Assert(agent.QueueOfflineSave(10), "A repeated slot request must be coalesced.");
            Assert(agent.PendingOfflineSaveCount == 1, "Duplicate slots must not consume queue capacity.");

            for (int slot = 11; slot < 10 + JsonSynapseAgent.OfflineQueueCapacity; slot++)
                Assert(agent.QueueOfflineSave(slot), "A slot within capacity must be accepted.");

            Assert(
                agent.PendingOfflineSaveCount == JsonSynapseAgent.OfflineQueueCapacity,
                "The offline queue must stop at its fixed capacity.");
            Assert(!agent.QueueOfflineSave(99), "A full offline queue must reject new slots.");
            Assert(agent.LastQueueError == "offline_save_queue_full",
                "Queue overflow must be surfaced with an explicit reason.");
            AssertThrows<ArgumentOutOfRangeException>(
                () => agent.QueueOfflineSave(0),
                "Invalid slots must not enter the offline queue.");
        }
        finally
        {
            agent.Free();
        }
    }

    private static JsonSynapseDecision Evaluate(
        bool payloadValid,
        bool schemaCompatible,
        bool backupRecoveryRequired,
        bool offlineQueuePending,
        in JsonSynapseBiasSnapshot bias) =>
        JsonSynapseRules.Evaluate(
            payloadValid,
            schemaCompatible,
            backupRecoveryRequired,
            offlineQueuePending,
            bias);

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void AssertThrows<TException>(Action action, string message)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException(message);
    }

    private static void RemoveCorruptBackupsForSlot(int slot)
    {
        using DirAccess? directory = DirAccess.Open("user://");
        if (directory is null)
            throw new InvalidOperationException("Could not open the user data directory for test cleanup.");

        string prefix = $"corrupt_backup_{slot}_";
        directory.ListDirBegin();
        string fileName = directory.GetNext();
        while (!string.IsNullOrEmpty(fileName))
        {
            if (fileName.StartsWith(prefix, StringComparison.Ordinal))
            {
                Error error = DirAccess.RemoveAbsolute(
                    ProjectSettings.GlobalizePath($"user://{fileName}"));
                if (error != Error.Ok)
                    throw new InvalidOperationException($"Could not remove test backup '{fileName}': {error}.");
            }

            fileName = directory.GetNext();
        }
        directory.ListDirEnd();
    }
}
