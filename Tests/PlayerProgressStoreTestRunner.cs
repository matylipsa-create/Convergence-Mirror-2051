using Godot;
using System;
using ConquerOfDarkness.Data;
using Sinerys.Core.Persistence;

namespace Sinerys.Vision.Tests;

public partial class PlayerProgressStoreTestRunner : Node
{
    private const string SavePath = "user://player_progress.json";

    private int _passed;
    private int _failed;

    public override void _Ready()
    {
        GD.Print("=== PLAYER PROGRESS STORE TESTS ===");
        RunTest("TryDeserialize rejects invalid JSON", TestInvalidJson);
        RunTest("TryDeserialize accepts valid JSON", TestValidJson);
        RunTest("TryDeserialize rejects negative RunCount", TestNegativeRunCount);
        RunTest("TryDeserialize rejects negative Act One counts", TestNegativeActOneCounts);
        RunTest("TryDeserialize rejects out-of-range SystemGlitchLevel", TestGlitchOutOfRange);
        RunTest("Legacy Core profile migrates without changing meaning", TestLegacyCoreProfileMigration);
        RunTest("PlayerProgressStore saves and loads", TestStoreRoundtrip);
        RunTest("Progress writes are atomic and recover from a backup", TestAtomicRecovery);
        GD.Print($"=== RESULT: {_passed} passed / {_failed} failed ===");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private static void TestInvalidJson()
    {
        DeserializationResult<PlayerProgressData> result = PlayerProgressData.TryDeserialize("{ invalid }");
        Assert(!result.Success, "Invalid JSON was accepted.");
    }

    private static void TestValidJson()
    {
        PlayerProgressData source = new()
        {
            RunCount = 5,
            SystemGlitchLevel = 42,
            BreachesContained = 7,
            JinetesDefeated = 3,
            TotalKarma = -12.5f
        };
        DeserializationResult<PlayerProgressData> result = PlayerProgressData.TryDeserialize(source.Serialize());
        Assert(result.Success, $"Valid JSON was rejected: {result.ErrorMessage}");
        Assert(result.Data is not null && result.Data.RunCount == 5, "RunCount did not round-trip.");
        Assert(result.Data is not null &&
            result.Data.BreachesContained == source.BreachesContained &&
            result.Data.JinetesDefeated == source.JinetesDefeated &&
            result.Data.TotalKarma == source.TotalKarma,
            "Act One progress did not round-trip.");
    }

    private static void TestNegativeRunCount()
    {
        DeserializationResult<PlayerProgressData> result =
            PlayerProgressData.TryDeserialize("{\"runCount\":-1,\"systemGlitchLevel\":0}");
        Assert(!result.Success, "Negative RunCount was accepted.");
    }

    private static void TestGlitchOutOfRange()
    {
        DeserializationResult<PlayerProgressData> result =
            PlayerProgressData.TryDeserialize("{\"runCount\":0,\"systemGlitchLevel\":200}");
        Assert(!result.Success, "Out-of-range SystemGlitchLevel was accepted.");
    }

    private static void TestNegativeActOneCounts()
    {
        DeserializationResult<PlayerProgressData> result =
            PlayerProgressData.TryDeserialize(
                "{\"runCount\":0,\"systemGlitchLevel\":0,\"breachesContained\":-1}");
        Assert(!result.Success, "Negative Act One breach count was accepted.");
    }

    private static void TestLegacyCoreProfileMigration()
    {
        DeserializationResult<PlayerProgressData> result =
            PlayerProgressData.TryDeserialize(
                "{\"runCount\":1,\"systemGlitchLevel\":0,\"mutagenType\":\"aegisAiOverclock\"}");
        Assert(result.Success, $"Legacy progress was rejected: {result.ErrorMessage}");
        Assert(result.Data is not null &&
            result.Data.MutagenType == MutagenType.AegisAiOverclock &&
            result.Data.CoreMutagenProfile == MutagenType.AegisAiOverclock,
            "Legacy AegisAiOverclock profile did not migrate consistently.");
    }

    private void TestStoreRoundtrip()
    {
        bool hadPreviousSave = FileAccess.FileExists(SavePath);
        string previousSave = hadPreviousSave ? ReadSaveFile() : string.Empty;
        PlayerProgressStore store = new();
        try
        {
            AddChild(store);
            store.CurrentProgress.RunCount = 3;
            store.CurrentProgress.SystemGlitchLevel = 25;
            store.CurrentProgress.BreachesContained = 6;
            store.CurrentProgress.JinetesDefeated = 2;
            store.CurrentProgress.TotalKarma = -4.5f;
            Assert(store.Save(), "Save failed.");
            Assert(store.Load(), "Load failed.");
            Assert(store.CurrentProgress.RunCount == 3, "RunCount did not persist.");
            Assert(store.CurrentProgress.SystemGlitchLevel == 25, "SystemGlitchLevel did not persist.");
            Assert(store.CurrentProgress.BreachesContained == 6, "Contained breach count did not persist.");
            Assert(store.CurrentProgress.JinetesDefeated == 2, "Defeated Jinete count did not persist.");
            Assert(store.CurrentProgress.TotalKarma == -4.5f, "Total karma did not persist.");
        }
        finally
        {
            store.Free();
            RestoreSaveFile(hadPreviousSave, previousSave);
        }
    }

    private static void TestAtomicRecovery()
    {
        string path = $"user://progress_recovery_{OS.GetProcessId()}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.json";
        string[] sidecars =
        {
            path, $"{path}.bak", $"{path}.bak.tmp", $"{path}.tmp",
            $"{path}.swap", $"{path}.recovery.tmp"
        };

        try
        {
            PlayerProgressData oldProgress = new() { RunCount = 4, SystemGlitchLevel = 12 };
            PlayerProgressData newProgress = new() { RunCount = 5, SystemGlitchLevel = 34 };
            Assert(
                PlayerProgressStore.TryWriteAtomically(path, oldProgress.Serialize(), out string firstError),
                $"Initial atomic write failed: {firstError}");
            Assert(
                PlayerProgressStore.TryWriteAtomically(path, newProgress.Serialize(), out string secondError),
                $"Replacement atomic write failed: {secondError}");

            WriteText(path, "{ invalid primary");
            Assert(
                PlayerProgressStore.TryLoadRecoverable(path, out PlayerProgressData? recovered, out string loadError),
                $"Backup recovery failed: {loadError}");
            Assert(recovered is not null && recovered.RunCount == 4,
                "Recovery did not restore the last valid progress backup.");
            Assert(FileAccess.FileExists(path), "Recovery did not restore a primary save.");
        }
        finally
        {
            foreach (string sidecar in sidecars)
            {
                if (FileAccess.FileExists(sidecar))
                    DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(sidecar));
            }
        }
    }

    private static void WriteText(string path, string value)
    {
        using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (file is null)
            throw new InvalidOperationException($"Could not write '{path}': {FileAccess.GetOpenError()}.");

        file.StoreString(value);
        file.Flush();
        if (file.GetError() != Error.Ok)
            throw new InvalidOperationException($"Could not flush '{path}': {file.GetError()}.");
    }

    private static string ReadSaveFile()
    {
        using FileAccess? file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
        if (file is null)
        {
            throw new InvalidOperationException($"Could not read existing test save: {FileAccess.GetOpenError()}.");
        }

        return file.GetAsText();
    }

    private static void RestoreSaveFile(bool hadPreviousSave, string previousSave)
    {
        if (!hadPreviousSave)
        {
            if (FileAccess.FileExists(SavePath) &&
                DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(SavePath)) != Error.Ok)
            {
                throw new InvalidOperationException("Could not remove the temporary test save.");
            }

            return;
        }

        using FileAccess? file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (file is null)
        {
            throw new InvalidOperationException($"Could not restore existing test save: {FileAccess.GetOpenError()}.");
        }

        file.StoreString(previousSave);
        file.Flush();
        if (file.GetError() != Error.Ok)
        {
            throw new InvalidOperationException("Could not write back the original test save.");
        }
    }

    private void RunTest(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            GD.Print($"[PASS] {name}");
        }
        catch (Exception exception)
        {
            _failed++;
            GD.PrintErr($"[FAIL] {name}: {exception.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
