using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace ConquerOfDarkness;

public partial class UserSettingsManager : Node
{
    public const string SettingsPath = "user://user_settings.json";

    private static UserSettingsManager? _instance;

    private static readonly Dictionary<string, float> DefaultBusVolumesDb = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Master"] = 0.0f,
        ["Music"] = -12.0f,
        ["SFX"] = -18.0f,
        ["ProceduralAmbience"] = -24.0f,
        ["Microphone"] = 0.0f,
    };

    private static readonly Dictionary<string, Key> DefaultKeyBindings = new(StringComparer.Ordinal)
    {
        ["move_forward"] = Key.W,
        ["move_back"] = Key.S,
        ["move_left"] = Key.A,
        ["move_right"] = Key.D,
        ["jump"] = Key.Space,
        ["parry"] = Key.Q,
        ["melee"] = Key.V,
        ["crouch"] = Key.Ctrl,
        ["transform"] = Key.T,
        ["aegis_sync"] = Key.Z,
        ["harpoon"] = Key.F,
        ["harpoon_mode"] = Key.R,
        ["spectrum_visor"] = Key.B,
        ["cycle_mutagen"] = Key.X,
        ["interact"] = Key.E,
        ["pause"] = Key.Escape,
        ["open_gallery"] = Key.G,
        ["dodge"] = Key.Shift,
        ["camera_cycle"] = Key.C,
        ["tactical_camera"] = Key.U,
        ["medkit"] = Key.H,
        ["armor_patch"] = Key.J,
        ["tactical_lidar"] = Key.L,
        ["shelter_menu"] = Key.Tab
    };

    private readonly Dictionary<string, float> _busVolumesDb = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Master"] = 0.0f,
        ["Music"] = -12.0f,
        ["SFX"] = -18.0f,
        ["ProceduralAmbience"] = -24.0f,
        ["Microphone"] = 0.0f,
    };
    private readonly Dictionary<string, bool> _busMuted = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Master"] = false,
        ["Music"] = false,
        ["SFX"] = false,
        ["ProceduralAmbience"] = false,
        ["Microphone"] = false,
    };
    private readonly Dictionary<string, Key> _keyBindings = new(DefaultKeyBindings, StringComparer.Ordinal);

    private int _qualityModeIndex;
    private float _frameRateCap = 120.0f;
    private bool _vsyncEnabled;
    private bool _fullscreen;
    private float _sensitivity;
    private bool _invertY;
    private float _fov;
    private bool _subtitles;
    private bool _accessibility;
    private bool _hasLoadedSettings;

    public bool IsCapturingKeyBinding { get; private set; }

    public static UserSettingsManager Instance =>
        _instance ?? throw new InvalidOperationException("UserSettingsManager is not initialized.");

    public UserSettingsManager()
    {
        _qualityModeIndex = (int)GraphicsQualityMode.Auto;
        _frameRateCap = 120.0f;
        _vsyncEnabled = false;
        _fullscreen = false;
        _sensitivity = 1.0f;
        _fov = 75.0f;
    }

    public override void _Ready()
    {
        _instance = this;
        Load();
        ApplyAudio();
        ApplyInputBindings();
        if (_hasLoadedSettings)
        {
            ApplyGraphics();
        }

        GD.Print($"[UserSettings] User settings ready from {SettingsPath}.");
    }

    public override void _ExitTree()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public int QualityModeIndex { get => _qualityModeIndex; private set => _qualityModeIndex = value; }

    public float FrameRateCap { get => _frameRateCap; private set => _frameRateCap = value; }

    public bool VsyncEnabled { get => _vsyncEnabled; private set => _vsyncEnabled = value; }

    public bool Fullscreen { get => _fullscreen; private set => _fullscreen = value; }

    public float Sensitivity { get => _sensitivity; private set => _sensitivity = value; }

    public bool InvertY { get => _invertY; private set => _invertY = value; }

    public float Fov { get => _fov; private set => _fov = value; }

    public bool Subtitles { get => _subtitles; private set => _subtitles = value; }

    public bool Accessibility { get => _accessibility; private set => _accessibility = value; }

    public float GetBusVolumeDb(string busName) => _busVolumesDb.TryGetValue(busName, out float value) ? value : 0.0f;

    public void SetBusVolumeDb(string busName, float volumeDb)
    {
        _busVolumesDb[busName] = volumeDb;
    }

    public bool GetBusMuted(string busName) => _busMuted.TryGetValue(busName, out bool value) && value;

    public Key GetKeyBinding(string action) =>
        _keyBindings.TryGetValue(action, out Key key)
            ? key
            : throw new ArgumentException($"No key binding is configured for action '{action}'.", nameof(action));

    public bool IsKeyBindingUsedByOtherAction(Key key, string action) =>
        _keyBindings.Any(binding => binding.Key != action && binding.Value == key);

    public void SetKeyBinding(string action, Key key)
    {
        if (!_keyBindings.ContainsKey(action))
            throw new ArgumentException($"No key binding is configured for action '{action}'.", nameof(action));
        if (key == Key.None)
            throw new ArgumentOutOfRangeException(nameof(key));
        if (IsKeyBindingUsedByOtherAction(key, action))
            throw new InvalidOperationException($"Key '{key}' is already assigned to another action.");

        _keyBindings[action] = key;
        ApplyKeyBinding(action, key);
    }

    public void SetKeyBindingCaptureActive(bool active)
    {
        IsCapturingKeyBinding = active;
    }

    public void SetBusMuted(string busName, bool muted)
    {
        _busMuted[busName] = muted;
    }

    public void SetQualityMode(int qualityModeIndex)
    {
        _qualityModeIndex = qualityModeIndex;
    }

    public void SetFrameRateCap(float frameRateCap)
    {
        _frameRateCap = frameRateCap;
    }

    public void SetVSyncEnabled(bool vsyncEnabled)
    {
        _vsyncEnabled = vsyncEnabled;
    }

    public void SetFullscreen(bool fullscreen)
    {
        _fullscreen = fullscreen;
    }

    public void SetSensitivity(float sensitivity)
    {
        _sensitivity = sensitivity;
    }

    public void SetInvertY(bool invertY)
    {
        _invertY = invertY;
    }

    public void SetFov(float fov)
    {
        _fov = fov;
    }

    public void SetSubtitles(bool subtitles)
    {
        _subtitles = subtitles;
    }

    public void SetAccessibility(bool accessibility)
    {
        _accessibility = accessibility;
    }

    public void Load()
    {
        if (!FileAccess.FileExists(SettingsPath))
        {
            return;
        }

        var file = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PushError($"[UserSettings] Could not open '{SettingsPath}' for reading: {FileAccess.GetOpenError()}.");
            return;
        }

        string json = file.GetAsText();
        file.Close();
        if (string.IsNullOrWhiteSpace(json))
        {
            return;
        }

        _hasLoadedSettings = true;
        Variant parsed = Json.ParseString(json);
        if (parsed.VariantType != Variant.Type.Dictionary)
        {
            GD.PushError($"[UserSettings] Settings file '{SettingsPath}' does not contain a JSON object.");
            return;
        }

        Godot.Collections.Dictionary data = parsed.AsGodotDictionary();
        if (data.TryGetValue("quality_mode", out Variant qualityVariant) && qualityVariant.VariantType == Variant.Type.Int)
        {
            _qualityModeIndex = (int)qualityVariant.AsDouble();
        }

        if (TryGetNumericValue(data, "frame_rate_cap", out float frameRateCap))
        {
            _frameRateCap = frameRateCap;
        }

        if (data.TryGetValue("vsync", out Variant vsyncVariant) && vsyncVariant.VariantType == Variant.Type.Bool)
        {
            _vsyncEnabled = vsyncVariant.AsBool();
        }

        if (data.TryGetValue("fullscreen", out Variant fullscreenVariant) &&
            fullscreenVariant.VariantType == Variant.Type.Bool)
        {
            _fullscreen = fullscreenVariant.AsBool();
        }

        if (data.TryGetValue("bindings", out Variant bindingsVariant) &&
            bindingsVariant.VariantType == Variant.Type.Dictionary)
        {
            Godot.Collections.Dictionary bindings = bindingsVariant.AsGodotDictionary();
            foreach (string action in DefaultKeyBindings.Keys)
            {
                if (!bindings.TryGetValue(action, out Variant keyVariant) ||
                    (keyVariant.VariantType != Variant.Type.Int && keyVariant.VariantType != Variant.Type.Float))
                {
                    continue;
                }

                double rawKey = keyVariant.AsDouble();
                if (!double.IsFinite(rawKey) || rawKey < 0.0 || rawKey > int.MaxValue)
                    continue;

                Key key = (Key)(int)rawKey;
                if (key == Key.None || !Enum.IsDefined(typeof(Key), key))
                    continue;
                if (IsKeyBindingUsedByOtherAction(key, action))
                {
                    GD.PushWarning(
                        $"[UserSettings] Ignoring '{action}' binding '{key}' because another action already uses it.");
                    continue;
                }

                _keyBindings[action] = key;
            }
        }

        if (TryGetNumericValue(data, "sensitivity", out float sensitivity))
        {
            _sensitivity = sensitivity;
        }

        if (data.TryGetValue("invert_y", out Variant invertVariant) && invertVariant.VariantType == Variant.Type.Bool)
        {
            _invertY = invertVariant.AsBool();
        }

        if (TryGetNumericValue(data, "fov", out float fov))
        {
            _fov = fov;
        }

        if (data.TryGetValue("subtitles", out Variant subtitlesVariant) && subtitlesVariant.VariantType == Variant.Type.Bool)
        {
            _subtitles = subtitlesVariant.AsBool();
        }

        if (data.TryGetValue("accessibility", out Variant accessibilityVariant) && accessibilityVariant.VariantType == Variant.Type.Bool)
        {
            _accessibility = accessibilityVariant.AsBool();
        }

        if (TryGetNumericValue(data, "music_bus_db", out float musicVolumeDb))
        {
            _busVolumesDb["Music"] = musicVolumeDb;
        }

        if (TryGetNumericValue(data, "sfx_bus_db", out float sfxVolumeDb))
        {
            _busVolumesDb["SFX"] = sfxVolumeDb;
        }

        if (TryGetNumericValue(data, "master_bus_db", out float masterVolumeDb))
        {
            _busVolumesDb["Master"] = masterVolumeDb;
        }

        if (TryGetNumericValue(data, "procedural_ambience_bus_db", out float ambienceVolumeDb))
        {
            _busVolumesDb["ProceduralAmbience"] = ambienceVolumeDb;
        }

        if (TryGetNumericValue(data, "microphone_bus_db", out float microphoneVolumeDb))
        {
            _busVolumesDb["Microphone"] = microphoneVolumeDb;
        }

        if (data.TryGetValue("music_muted", out Variant musicMuted) && musicMuted.VariantType == Variant.Type.Bool)
        {
            _busMuted["Music"] = musicMuted.AsBool();
        }

        if (data.TryGetValue("sfx_muted", out Variant sfxMuted) && sfxMuted.VariantType == Variant.Type.Bool)
        {
            _busMuted["SFX"] = sfxMuted.AsBool();
        }

        if (data.TryGetValue("procedural_ambience_muted", out Variant proceduralMuted) && proceduralMuted.VariantType == Variant.Type.Bool)
        {
            _busMuted["ProceduralAmbience"] = proceduralMuted.AsBool();
        }

        if (data.TryGetValue("master_muted", out Variant masterMuted) && masterMuted.VariantType == Variant.Type.Bool)
        {
            _busMuted["Master"] = masterMuted.AsBool();
        }

        if (data.TryGetValue("microphone_muted", out Variant microphoneMuted) && microphoneMuted.VariantType == Variant.Type.Bool)
        {
            _busMuted["Microphone"] = microphoneMuted.AsBool();
        }
    }

    private static bool TryGetNumericValue(
        Godot.Collections.Dictionary data,
        string key,
        out float value)
    {
        value = 0.0f;
        if (!data.TryGetValue(key, out Variant variant) ||
            (variant.VariantType != Variant.Type.Int && variant.VariantType != Variant.Type.Float))
        {
            return false;
        }

        double numericValue = variant.AsDouble();
        if (!double.IsFinite(numericValue) || numericValue < -float.MaxValue || numericValue > float.MaxValue)
            return false;

        value = (float)numericValue;
        return true;
    }

    public void Save()
    {
        string bindingsJson = string.Join(", ",
            _keyBindings.Select(binding => $"\"{binding.Key}\": {(int)binding.Value}"));
        string json = "{"
            + "\n  \"quality_mode\": " + _qualityModeIndex.ToString(CultureInfo.InvariantCulture) + ","
            + "\n  \"frame_rate_cap\": " + _frameRateCap.ToString(CultureInfo.InvariantCulture) + ","
            + "\n  \"vsync\": " + (_vsyncEnabled ? "true" : "false") + ","
            + "\n  \"fullscreen\": " + (_fullscreen ? "true" : "false") + ","
            + "\n  \"bindings\": {" + bindingsJson + "},"
            + "\n  \"sensitivity\": " + _sensitivity.ToString(CultureInfo.InvariantCulture) + ","
            + "\n  \"invert_y\": " + (_invertY ? "true" : "false") + ","
            + "\n  \"fov\": " + _fov.ToString(CultureInfo.InvariantCulture) + ","
            + "\n  \"subtitles\": " + (_subtitles ? "true" : "false") + ","
            + "\n  \"accessibility\": " + (_accessibility ? "true" : "false") + ","
            + "\n  \"music_bus_db\": " + _busVolumesDb["Music"].ToString(CultureInfo.InvariantCulture) + ","
            + "\n  \"sfx_bus_db\": " + _busVolumesDb["SFX"].ToString(CultureInfo.InvariantCulture) + ","
            + "\n  \"master_bus_db\": " + _busVolumesDb["Master"].ToString(CultureInfo.InvariantCulture) + ","
            + "\n  \"procedural_ambience_bus_db\": " + _busVolumesDb["ProceduralAmbience"].ToString(CultureInfo.InvariantCulture) + ","
            + "\n  \"microphone_bus_db\": " + _busVolumesDb["Microphone"].ToString(CultureInfo.InvariantCulture) + ","
            + "\n  \"music_muted\": " + (_busMuted["Music"] ? "true" : "false") + ","
            + "\n  \"sfx_muted\": " + (_busMuted["SFX"] ? "true" : "false") + ","
            + "\n  \"procedural_ambience_muted\": " + (_busMuted["ProceduralAmbience"] ? "true" : "false") + ","
            + "\n  \"master_muted\": " + (_busMuted["Master"] ? "true" : "false") + ","
            + "\n  \"microphone_muted\": " + (_busMuted["Microphone"] ? "true" : "false")
            + "\n}";
        var file = FileAccess.Open(SettingsPath, FileAccess.ModeFlags.Write);
        if (file == null)
        {
            GD.PushError($"[UserSettings] Could not open '{SettingsPath}' for writing: {FileAccess.GetOpenError()}.");
            return;
        }

        file.StoreString(json);
        file.Close();
    }

    public void Apply()
    {
        ApplyAudio();
        ApplyGraphics();
    }

    public void ApplyAudio()
    {
        foreach (KeyValuePair<string, float> busVolume in _busVolumesDb)
        {
            int busIndex = AudioServer.GetBusIndex(busVolume.Key);
            if (busIndex < 0)
                throw new InvalidOperationException($"Required audio bus '{busVolume.Key}' is missing.");

            AudioServer.SetBusVolumeDb(busIndex, busVolume.Value);
        }

        foreach (KeyValuePair<string, bool> busMute in _busMuted)
        {
            int busIndex = AudioServer.GetBusIndex(busMute.Key);
            if (busIndex < 0)
                throw new InvalidOperationException($"Required audio bus '{busMute.Key}' is missing.");

            AudioServer.SetBusMute(busIndex, busMute.Value);
        }
    }

    public void ApplyGraphics()
    {
        AdaptiveGraphicsManager? graphics = GetTree().Root.GetNodeOrNull("/root/AdaptiveGraphics") as AdaptiveGraphicsManager;
        if (graphics is not null)
        {
            graphics.SetQualityMode((GraphicsQualityMode)_qualityModeIndex);
        }

        PerformanceMonitor? monitor = GetTree().Root.GetNodeOrNull("/root/PerformanceMonitor") as PerformanceMonitor;
        if (monitor is not null)
        {
            monitor.SetTargetFps((int)Mathf.Max(30.0f, _frameRateCap));
        }

        ProjectSettings.SetSetting("display/vsync/enable", _vsyncEnabled);
        DisplayServer.WindowSetVsyncMode(
            _vsyncEnabled ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        DisplayServer.WindowSetMode(
            _fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed);
    }

    public void ApplyInputBindings()
    {
        foreach (KeyValuePair<string, Key> binding in _keyBindings)
            ApplyKeyBinding(binding.Key, binding.Value);
    }

    private static void ApplyKeyBinding(string action, Key key)
    {
        StringName actionName = new(action);
        if (!InputMap.HasAction(actionName))
            throw new InvalidOperationException($"Input action '{action}' is missing from project.godot.");

        foreach (InputEvent inputEvent in InputMap.ActionGetEvents(actionName))
        {
            if (inputEvent is InputEventKey)
                InputMap.ActionEraseEvent(actionName, inputEvent);
        }

        InputMap.ActionAddEvent(actionName, new InputEventKey
        {
            PhysicalKeycode = key,
            Device = -1
        });
    }

    public void ResetToDefaults()
    {
        _qualityModeIndex = (int)GraphicsQualityMode.Auto;
        _frameRateCap = 120.0f;
        _vsyncEnabled = false;
        _fullscreen = false;
        _sensitivity = 1.0f;
        _invertY = false;
        _fov = 75.0f;
        _subtitles = true;
        _accessibility = false;
        _keyBindings.Clear();
        foreach (KeyValuePair<string, Key> binding in DefaultKeyBindings)
            _keyBindings.Add(binding.Key, binding.Value);
        ApplyInputBindings();

        foreach (string busName in new List<string>(_busVolumesDb.Keys))
        {
            _busVolumesDb[busName] = DefaultBusVolumesDb[busName];
        }

        foreach (string busName in new List<string>(_busMuted.Keys))
        {
            _busMuted[busName] = false;
        }
    }
}
