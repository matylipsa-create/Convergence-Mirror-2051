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
        RunTest("TryDeserialize rejects out-of-range SystemGlitchLevel", TestGlitchOutOfRange);
        RunTest("PlayerProgressStore saves and loads", TestStoreRoundtrip);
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
        PlayerProgressData source = new() { RunCount = 5, SystemGlitchLevel = 42 };
        DeserializationResult<PlayerProgressData> result = PlayerProgressData.TryDeserialize(source.Serialize());
        Assert(result.Success, $"Valid JSON was rejected: {result.ErrorMessage}");
        Assert(result.Data is not null && result.Data.RunCount == 5, "RunCount did not round-trip.");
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
            Assert(store.Save(), "Save failed.");
            Assert(store.Load(), "Load failed.");
            Assert(store.CurrentProgress.RunCount == 3, "RunCount did not persist.");
            Assert(store.CurrentProgress.SystemGlitchLevel == 25, "SystemGlitchLevel did not persist.");
        }
        finally
        {
            store.Free();
            RestoreSaveFile(hadPreviousSave, previousSave);
        }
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
