using System;
using Godot;
using Convergence.UI;

namespace ConquerOfDarkness;

public partial class OptionsController : Control
{
    private static readonly (string Label, string Action)[] RebindableActions =
    {
        ("Move forward", "move_forward"),
        ("Move backward", "move_back"),
        ("Move left", "move_left"),
        ("Move right", "move_right"),
        ("Jump", "jump"),
        ("Parry", "parry"),
        ("Melee", "melee"),
        ("Crouch", "crouch"),
        ("Transform AEGIS", "transform"),
        ("Deploy / fuse AEGIS", "aegis_sync"),
        ("Harpoon", "harpoon"),
        ("Harpoon mode", "harpoon_mode"),
        ("Spectrum visor", "spectrum_visor"),
        ("Cycle mutagen", "cycle_mutagen"),
        ("Interact", "interact"),
        ("Pause", "pause"),
        ("Shooting gallery", "open_gallery"),
        ("Dodge", "dodge"),
        ("Cycle camera", "camera_cycle"),
        ("Tactical camera", "tactical_camera"),
        ("Use medkit", "medkit"),
        ("Use armor patch", "armor_patch"),
        ("Tactical lidar", "tactical_lidar"),
        ("Shelter panel", "shelter_menu")
    };

    [Signal]
    public delegate void ClosedEventHandler();

    private VBoxContainer _content = null!;
    private ScrollContainer _tabViewport = null!;
    private VBoxContainer? _activeTab;
    private Func<VBoxContainer> _activeTabBuilder = null!;
    private UserSettingsManager _settings = null!;
    private HardwareCapabilityDetector? _detector;
    private bool _waitingForRebind;
    private string? _rebindingAction;
    private Label? _rebindStatus;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _settings = GetTree().Root.GetNodeOrNull("/root/UserSettingsManager") as UserSettingsManager
            ?? throw new InvalidOperationException("UserSettingsManager autoload is unavailable.");
        _detector = GetTree().Root.GetNodeOrNull("/root/HardwareCapabilityDetector") as HardwareCapabilityDetector;

        BuildUi();
        GD.Print("[Options] Options scene initialized.");
    }

    public override void _UnhandledKeyInput(InputEvent @event)
    {
        if (!_waitingForRebind || @event is not InputEventKey { Pressed: true, Echo: false } keyEvent)
            return;

        Key key = keyEvent.PhysicalKeycode != Key.None ? keyEvent.PhysicalKeycode : keyEvent.Keycode;
        if (key == Key.Escape)
        {
            CancelRebind();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (key == Key.None || _rebindingAction is null)
        {
            GetViewport().SetInputAsHandled();
            return;
        }
        if (_settings.IsKeyBindingUsedByOtherAction(key, _rebindingAction))
        {
            if (_rebindStatus is not null)
                _rebindStatus.Text = $"{key} is already assigned. Choose another key.";
            GetViewport().SetInputAsHandled();
            return;
        }

        _settings.SetKeyBinding(_rebindingAction, key);
        _settings.Save();
        _waitingForRebind = false;
        _rebindingAction = null;
        _settings.SetKeyBindingCaptureActive(false);
        ShowTab(_activeTabBuilder);
        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree()
    {
        if (_settings is not null && GodotObject.IsInstanceValid(_settings))
            _settings.SetKeyBindingCaptureActive(false);
    }

    private void BuildUi()
    {
        var margin = new MarginContainer();
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        margin.AddThemeConstantOverride("margin_left", 24);
        margin.AddThemeConstantOverride("margin_top", 20);
        margin.AddThemeConstantOverride("margin_right", 24);
        margin.AddThemeConstantOverride("margin_bottom", 20);
        AddChild(margin);

        _content = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        _content.AddThemeConstantOverride("separation", 10);
        margin.AddChild(_content);

        var navigation = new HBoxContainer();
        navigation.AddThemeConstantOverride("separation", 8);
        _content.AddChild(navigation);

        Button backButton = new() { Text = "Volver" };
        backButton.Pressed += OnBackPressed;
        navigation.AddChild(backButton);

        Button graphicsTabButton = new() { Text = "Gráficas" };
        graphicsTabButton.Pressed += () => ShowTab(BuildGraphicsTab);
        navigation.AddChild(graphicsTabButton);

        Button audioTabButton = new() { Text = "Audio" };
        audioTabButton.Pressed += () => ShowTab(BuildAudioTab);
        navigation.AddChild(audioTabButton);

        Button controlsTabButton = new() { Text = "Controles" };
        controlsTabButton.Pressed += () => ShowTab(BuildControlsTab);
        navigation.AddChild(controlsTabButton);

        _tabViewport = new ScrollContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        _content.AddChild(_tabViewport);
        ShowTab(BuildGraphicsTab);
        UiNavigation.ConfigureAllButtons(this);
    }

    private VBoxContainer BuildGraphicsTab()
    {
        var tab = CreateTab();
        tab.AddChild(new Label { Text = "PERFORMANCE PRESET" });

        var profiles = new HBoxContainer();
        profiles.AddThemeConstantOverride("separation", 8);
        tab.AddChild(profiles);
        foreach (PerformanceProfile profile in Enum.GetValues<PerformanceProfile>())
        {
            Button profileButton = new()
            {
                Text = profile.ToString(),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            profileButton.Pressed += () => ApplyProfile(profile);
            profiles.AddChild(profileButton);
        }

        Button applyRecommendedButton = new()
        {
            Text = "Apply hardware recommendation",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        applyRecommendedButton.Pressed += ApplyRecommendedProfile;
        tab.AddChild(applyRecommendedButton);

        tab.AddChild(new Label { Text = "GRAPHICS QUALITY" });
        var qualityModes = new HBoxContainer();
        qualityModes.AddThemeConstantOverride("separation", 8);
        tab.AddChild(qualityModes);
        foreach (GraphicsQualityMode mode in Enum.GetValues<GraphicsQualityMode>())
        {
            Button modeButton = new()
            {
                Text = mode.ToString(),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            modeButton.Pressed += () => ApplyQualityMode(mode);
            qualityModes.AddChild(modeButton);
        }

        var frameRateLabel = new Label { Text = $"Frame-rate limit: {_settings.FrameRateCap:0} FPS" };
        tab.AddChild(frameRateLabel);
        var frameRateSlider = new HSlider
        {
            MinValue = 30.0,
            MaxValue = 240.0,
            Step = 15.0,
            Value = _settings.FrameRateCap,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        frameRateSlider.ValueChanged += (double value) =>
        {
            frameRateLabel.Text = $"Frame-rate limit: {value:0} FPS";
            OnFrameRateChanged(value);
        };
        tab.AddChild(frameRateSlider);

        CheckBox vsyncCheckbox = new()
        {
            Text = "VSync",
            ButtonPressed = _settings.VsyncEnabled
        };
        vsyncCheckbox.Toggled += OnVSyncToggled;
        tab.AddChild(vsyncCheckbox);

        CheckBox fullscreenCheckbox = new()
        {
            Text = "Fullscreen",
            ButtonPressed = _settings.Fullscreen
        };
        fullscreenCheckbox.Toggled += OnFullscreenToggled;
        tab.AddChild(fullscreenCheckbox);
        return tab;
    }

    private VBoxContainer BuildAudioTab()
    {
        var tab = CreateTab();
        tab.AddChild(new Label { Text = "VOLUME" });

        foreach (string busName in new[]
        {
            "Master",
            "Music",
            "SFX",
            "ProceduralAmbience",
            "Microphone"
        })
        {
            tab.AddChild(new Label { Text = busName });
            var slider = new HSlider
            {
                MinValue = -60.0,
                MaxValue = 0.0,
                Step = 0.5,
                Value = _settings.GetBusVolumeDb(busName),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            slider.ValueChanged += (double value) => OnBusVolumeChanged(busName, (float)value);
            tab.AddChild(slider);

            var muteCheckbox = new CheckBox
            {
                Text = "Mute",
                ButtonPressed = _settings.GetBusMuted(busName)
            };
            muteCheckbox.Toggled += (bool pressed) => OnBusMuteToggled(busName, pressed);
            tab.AddChild(muteCheckbox);
        }

        return tab;
    }

    private VBoxContainer BuildControlsTab()
    {
        var tab = CreateTab();
        var sensitivityLabel = new Label { Text = $"Mouse sensitivity: {_settings.Sensitivity:0.00}" };
        tab.AddChild(sensitivityLabel);
        var sensitivitySlider = new HSlider
        {
            MinValue = 0.1,
            MaxValue = 3.0,
            Step = 0.05,
            Value = _settings.Sensitivity,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        sensitivitySlider.ValueChanged += (double value) =>
        {
            sensitivityLabel.Text = $"Mouse sensitivity: {value:0.00}";
            OnSensitivityChanged((float)value);
        };
        tab.AddChild(sensitivitySlider);

        var invertYButton = new Button
        {
            Text = _settings.InvertY ? "Invert Y: On" : "Invert Y: Off"
        };
        invertYButton.Pressed += () =>
        {
            _settings.SetInvertY(!_settings.InvertY);
            invertYButton.Text = _settings.InvertY ? "Invert Y: On" : "Invert Y: Off";
            _settings.Save();
        };
        tab.AddChild(invertYButton);

        var fovLabel = new Label { Text = $"Field of view: {_settings.Fov:0}°" };
        tab.AddChild(fovLabel);
        var fovSlider = new HSlider
        {
            MinValue = 20.0,
            MaxValue = 120.0,
            Step = 1.0,
            Value = _settings.Fov,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        fovSlider.ValueChanged += (double value) =>
        {
            fovLabel.Text = $"Field of view: {value:0}°";
            OnFovChanged((float)value);
        };
        tab.AddChild(fovSlider);

        var subtitlesCheckbox = new CheckBox
        {
            Text = "Subtitles",
            ButtonPressed = _settings.Subtitles
        };
        subtitlesCheckbox.Toggled += OnSubtitlesToggled;
        tab.AddChild(subtitlesCheckbox);

        var accessibilityCheckbox = new CheckBox
        {
            Text = "Accessibility options",
            ButtonPressed = _settings.Accessibility
        };
        accessibilityCheckbox.Toggled += OnAccessibilityToggled;
        tab.AddChild(accessibilityCheckbox);

        tab.AddChild(new Label { Text = "KEY BINDINGS  //  Select a key button, then press a key. Escape cancels." });
        foreach ((string label, string action) in RebindableActions)
        {
            var row = new HBoxContainer();
            row.AddChild(new Label
            {
                Text = label,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            });
            var bindingButton = new Button
            {
                Text = _settings.GetKeyBinding(action).ToString(),
                CustomMinimumSize = new Vector2(130.0f, 0.0f)
            };
            bindingButton.Pressed += () => BeginRebind(action, bindingButton);
            row.AddChild(bindingButton);
            tab.AddChild(row);
        }

        _rebindStatus = new Label { Text = "Mouse: fire/attack = left click; cast mutagen = right click." };
        tab.AddChild(_rebindStatus);

        var actions = new HBoxContainer();
        var saveButton = new Button { Text = "Save" };
        saveButton.Pressed += OnSavePressed;
        actions.AddChild(saveButton);
        var resetButton = new Button { Text = "Restore defaults" };
        resetButton.Pressed += OnResetPressed;
        actions.AddChild(resetButton);
        tab.AddChild(actions);
        return tab;
    }

    private static VBoxContainer CreateTab()
    {
        var tab = new VBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        tab.AddThemeConstantOverride("separation", 8);
        return tab;
    }

    private void ShowTab(Func<VBoxContainer> tabBuilder)
    {
        if (_waitingForRebind)
        {
            _waitingForRebind = false;
            _rebindingAction = null;
            _settings.SetKeyBindingCaptureActive(false);
        }

        if (_activeTab is not null)
        {
            _tabViewport.RemoveChild(_activeTab);
            _activeTab.QueueFree();
        }

        _activeTabBuilder = tabBuilder;
        _activeTab = tabBuilder();
        _tabViewport.AddChild(_activeTab);
        UiNavigation.ConfigureAllButtons(this);
    }

    private void BeginRebind(string action, Button button)
    {
        _waitingForRebind = true;
        _rebindingAction = action;
        _settings.SetKeyBindingCaptureActive(true);
        button.Text = "Press a key...";
        if (_rebindStatus is not null)
            _rebindStatus.Text = $"Waiting for a key for {action}. Escape cancels.";
    }

    private void CancelRebind()
    {
        _waitingForRebind = false;
        _rebindingAction = null;
        _settings.SetKeyBindingCaptureActive(false);
        ShowTab(_activeTabBuilder);
    }

    private void ApplyProfile(PerformanceProfile profile)
    {
        int fps = HardwareCapabilityDetector.GetFrameRateForProfile(profile);
        GraphicsQualityMode mode = HardwareCapabilityDetector.GetQualityModeForProfile(profile);
        _settings.SetQualityMode((int)mode);
        _settings.SetFrameRateCap(fps);
        _settings.Save();
        _settings.Apply();
        GD.Print($"[Options] Performance profile applied: {profile} (fps={fps}, quality={mode}).");
        ShowTab(BuildGraphicsTab);
    }

    private void ApplyRecommendedProfile()
    {
        _detector ??= GetTree().Root.GetNodeOrNull("/root/HardwareCapabilityDetector") as HardwareCapabilityDetector;
        if (_detector is null)
            throw new InvalidOperationException("HardwareCapabilityDetector is unavailable.");

        PerformanceProfile profile = _detector.RecommendedProfile;
        _settings.SetQualityMode((int)HardwareCapabilityDetector.GetQualityModeForProfile(profile));
        _settings.SetFrameRateCap(HardwareCapabilityDetector.GetFrameRateForProfile(profile));
        _settings.Save();
        _settings.Apply();
        GD.Print($"[Options] Recommended hardware profile applied: {profile}.");
        ShowTab(BuildGraphicsTab);
    }

    private void ApplyQualityMode(GraphicsQualityMode mode)
    {
        _settings.SetQualityMode((int)mode);
        _settings.Save();
        _settings.Apply();
        GD.Print($"[Options] Quality mode applied: {mode}.");
        ShowTab(BuildGraphicsTab);
    }

    private void OnFrameRateChanged(double value)
    {
        _settings.SetFrameRateCap((float)value);
        _settings.Save();
        _settings.Apply();
    }

    private void OnVSyncToggled(bool pressed)
    {
        _settings.SetVSyncEnabled(pressed);
        _settings.Save();
        _settings.Apply();
    }

    private void OnFullscreenToggled(bool pressed)
    {
        _settings.SetFullscreen(pressed);
        _settings.Save();
        _settings.Apply();
    }

    private void OnBusVolumeChanged(string busName, float value)
    {
        _settings.SetBusVolumeDb(busName, value);
        _settings.ApplyAudio();
        _settings.Save();
    }

    private void OnBusMuteToggled(string busName, bool pressed)
    {
        _settings.SetBusMuted(busName, pressed);
        _settings.ApplyAudio();
        _settings.Save();
    }

    private void OnBackPressed()
    {
        if (GetTree().CurrentScene == this)
        {
            Error error = GetTree().ChangeSceneToFile("res://Scenes/UI/MainMenu.tscn");
            if (error != Error.Ok)
                GD.PushError($"[Options] Could not return to the main menu: {error}.");
            return;
        }

        EmitSignal(SignalName.Closed);
        QueueFree();
    }

    private void OnSensitivityChanged(float value) => _settings.SetSensitivity(value);

    private void OnFovChanged(float value) => _settings.SetFov(value);

    private void OnSubtitlesToggled(bool pressed)
    {
        _settings.SetSubtitles(pressed);
        _settings.Save();
    }

    private void OnAccessibilityToggled(bool pressed)
    {
        _settings.SetAccessibility(pressed);
        _settings.Save();
    }

    private void OnSavePressed()
    {
        _settings.Save();
        _settings.Apply();
        GD.Print("[Options] User settings saved.");
    }

    private void OnResetPressed()
    {
        _settings.ResetToDefaults();
        _settings.Save();
        _settings.Apply();
        ShowTab(_activeTabBuilder);
        GD.Print("[Options] User settings restored to defaults.");
    }
}
