using Godot;
using System;
using ConquerOfDarkness.Core;
using ConquerOfDarkness.Data;

namespace Sinerys.Core.Persistence;

[GlobalClass]
public partial class PlayerProgressStore : Node
{
    private const string SavePath = "user://player_progress.json";

    public PlayerProgressData CurrentProgress { get; private set; } = new();

    public override void _Ready()
    {
        Load();
    }

    public bool Save()
    {
        try
        {
            string json = CurrentProgress.Serialize();
            using FileAccess? file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
            if (file is null)
            {
                ReportError($"Could not open {SavePath} for writing: {FileAccess.GetOpenError()}.");
                return false;
            }

            file.StoreString(json);
            file.Flush();
            Error error = file.GetError();
            if (error != Error.Ok)
            {
                ReportError($"Could not write {SavePath}: {error}.");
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
        if (!FileAccess.FileExists(SavePath))
        {
            CurrentProgress = new PlayerProgressData();
            GD.Print("[PlayerProgressStore] No previous save; using default progress.");
            return true;
        }

        try
        {
            using FileAccess? file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
            if (file is null)
            {
                ReportError($"Could not open {SavePath} for reading: {FileAccess.GetOpenError()}.");
                return false;
            }

            string json = file.GetAsText();
            DeserializationResult<PlayerProgressData> result = PlayerProgressData.TryDeserialize(json);
            if (!result.Success || result.Data is null)
            {
                ReportError($"[PlayerProgressStore] Save is invalid: {result.ErrorMessage ?? "No data returned."}");
                CurrentProgress = new PlayerProgressData();
                return false;
            }

            CurrentProgress = result.Data;
            GD.Print("[PlayerProgressStore] Progress loaded.");
            return true;
        }
        catch (Exception exception)
        {
            ReportError($"[PlayerProgressStore] Load failed: {exception.Message}");
            CurrentProgress = new PlayerProgressData();
            return false;
        }
    }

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
