using Godot;
using System;
using System.Collections.Generic;
using ConquerOfDarkness.Core;
using ConquerOfDarkness.Data;

namespace Sinerys.Core.Persistence;

[GlobalClass]
public partial class PlayerProgressStore : Node
{
    private const string SavePath = "user://player_progress.json";
    private const string BackupPath = SavePath + ".bak";
    private const string SwapPath = SavePath + ".swap";

    private bool _loadFailed;

    public PlayerProgressData CurrentProgress { get; private set; } = new();

    public override void _Ready()
    {
        Load();
    }

    public bool Save()
    {
        if (_loadFailed)
        {
            ReportError("[PlayerProgressStore] Save blocked because loading failed; the previous save is preserved.");
            return false;
        }

        try
        {
            string json = CurrentProgress.Serialize();
            if (!TryWriteAtomically(SavePath, SaveAuthenticator.AppendHmac(json), out string error))
            {
                ReportError($"[PlayerProgressStore] Save failed: {error}");
                return false;
            }

            GD.Print($"[PlayerProgressStore] Progress saved ({json.Length} characters).");
            return true;
        }
        catch (Exception exception)
        {
            ReportError($"[PlayerProgressStore] Save failed: {exception.Message}");
            return false;
        }
    }

    public bool Load()
    {
        if (!FileAccess.FileExists(SavePath) &&
            !FileAccess.FileExists(BackupPath) &&
            !FileAccess.FileExists(SwapPath))
        {
            CurrentProgress = new PlayerProgressData();
            _loadFailed = false;
            GD.Print("[PlayerProgressStore] No previous save; using default progress.");
            return true;
        }

        try
        {
            if (!TryLoadRecoverable(SavePath, out PlayerProgressData? progress, out string error) ||
                progress is null)
            {
                ReportError($"[PlayerProgressStore] Load failed: {error}");
                CurrentProgress = new PlayerProgressData();
                _loadFailed = true;
                return false;
            }

            CurrentProgress = progress;
            _loadFailed = false;
            GD.Print("[PlayerProgressStore] Progress loaded.");
            return true;
        }
        catch (Exception exception)
        {
            ReportError($"[PlayerProgressStore] Load failed: {exception.Message}");
            CurrentProgress = new PlayerProgressData();
            _loadFailed = true;
            return false;
        }
    }

    internal static bool TryLoadRecoverable(
        string savePath,
        out PlayerProgressData? progress,
        out string error)
    {
        progress = null;
        var failures = new List<string>();
        string[] candidates = { savePath, $"{savePath}.bak", $"{savePath}.swap" };
        bool foundCandidate = false;

        foreach (string candidate in candidates)
        {
            if (!FileAccess.FileExists(candidate))
                continue;
            foundCandidate = true;

            if (!TryReadCandidate(candidate, out PlayerProgressData? loaded, out string candidateError))
            {
                failures.Add($"{candidate}:{candidateError}");
                continue;
            }

            if (candidate != savePath && !TryRestoreCandidate(candidate, savePath, out error))
                return false;

            progress = loaded;
            error = string.Empty;
            return true;
        }

        error = foundCandidate
            ? string.Join(" | ", failures)
            : "No progress save candidate exists.";
        return false;
    }

    internal static bool TryWriteAtomically(string savePath, string json, out string error)
    {
        string temporaryPath = $"{savePath}.tmp";
        string backupPath = $"{savePath}.bak";
        string backupTemporaryPath = $"{backupPath}.tmp";
        string displacedPath = $"{savePath}.swap";

        if (!TryWriteText(temporaryPath, json, out error))
            return false;
        if (!TryReadCandidate(temporaryPath, out _, out error))
        {
            TryRemoveFile(temporaryPath);
            return false;
        }

        bool hadPrevious = FileAccess.FileExists(savePath);
        if (hadPrevious)
        {
            if (!TryCopyTextFile(savePath, backupTemporaryPath, out error) ||
                !TryRemoveFile(backupPath) ||
                !TryRename(backupTemporaryPath, backupPath, out error))
            {
                TryRemoveFile(temporaryPath);
                TryRemoveFile(backupTemporaryPath);
                if (string.IsNullOrEmpty(error))
                    error = "Could not preserve the previous progress save.";
                return false;
            }

            if (!TryRemoveFile(displacedPath) || !TryRename(savePath, displacedPath, out error))
            {
                TryRemoveFile(temporaryPath);
                TryRemoveFile(backupTemporaryPath);
                if (string.IsNullOrEmpty(error))
                    error = "Could not move the previous progress save.";
                return false;
            }
        }

        if (!TryRename(temporaryPath, savePath, out error))
        {
            TryRemoveFile(temporaryPath);
            if (hadPrevious && !TryRename(displacedPath, savePath, out string rollbackError))
                error = $"{error}; rollback_failed:{rollbackError}";
            return false;
        }

        if (hadPrevious && !TryRemoveFile(displacedPath))
        {
            error = "New progress was saved, but the displaced file could not be removed.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryReadCandidate(
        string path,
        out PlayerProgressData? progress,
        out string error)
    {
        progress = null;
        using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (file is null)
        {
            error = $"Could not open '{path}': {FileAccess.GetOpenError()}.";
            return false;
        }

        if (!SaveAuthenticator.TryExtractPayload(
                file.GetAsText(),
                out string json,
                out _,
                out error))
        {
            return false;
        }

        DeserializationResult<PlayerProgressData> result = PlayerProgressData.TryDeserialize(json);
        if (!result.Success || result.Data is null)
        {
            error = result.ErrorMessage ?? "No progress data returned.";
            return false;
        }

        progress = result.Data;
        error = string.Empty;
        return true;
    }

    private static bool TryRestoreCandidate(string sourcePath, string savePath, out string error)
    {
        string temporaryPath = $"{savePath}.recovery.tmp";
        string corruptPath = $"{savePath}.corrupt.{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
        if (!TryCopyTextFile(sourcePath, temporaryPath, out error))
            return false;

        if (FileAccess.FileExists(savePath) && !TryRename(savePath, corruptPath, out error))
        {
            TryRemoveFile(temporaryPath);
            return false;
        }

        if (TryRename(temporaryPath, savePath, out error))
            return true;

        TryRemoveFile(temporaryPath);
        if (FileAccess.FileExists(corruptPath) && !TryRename(corruptPath, savePath, out string rollbackError))
            error = $"{error}; rollback_failed:{rollbackError}";
        return false;
    }

    private static bool TryWriteText(string path, string text, out string error)
    {
        using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (file is null)
        {
            error = $"Could not open '{path}' for writing: {FileAccess.GetOpenError()}.";
            return false;
        }

        file.StoreString(text);
        file.Flush();
        Error writeError = file.GetError();
        error = writeError == Error.Ok ? string.Empty : $"Could not write '{path}': {writeError}.";
        return writeError == Error.Ok;
    }

    private static bool TryCopyTextFile(string sourcePath, string destinationPath, out string error)
    {
        using FileAccess? source = FileAccess.Open(sourcePath, FileAccess.ModeFlags.Read);
        if (source is null)
        {
            error = $"Could not read '{sourcePath}': {FileAccess.GetOpenError()}.";
            return false;
        }

        return TryWriteText(destinationPath, source.GetAsText(), out error);
    }

    private static bool TryRename(string sourcePath, string destinationPath, out string error)
    {
        Error renameError = DirAccess.RenameAbsolute(
            ProjectSettings.GlobalizePath(sourcePath),
            ProjectSettings.GlobalizePath(destinationPath));
        error = renameError == Error.Ok
            ? string.Empty
            : $"Could not rename '{sourcePath}' to '{destinationPath}': {renameError}.";
        return renameError == Error.Ok;
    }

    private static bool TryRemoveFile(string path) =>
        !FileAccess.FileExists(path) ||
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path)) == Error.Ok;

    private static void ReportError(string message)
    {
        GD.PrintErr(message);
        try
        {
            EventBus eventBus = EventBus.Instance;
            if (GodotObject.IsInstanceValid(eventBus))
            {
                eventBus.EmitErrorLogged(message);
            }
        }
        catch (InvalidOperationException)
        {
            // EventBus is unavailable; GD.PrintErr already recorded the failure.
        }
    }
}
