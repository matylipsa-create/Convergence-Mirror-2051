using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public partial class OptionsController : Control
{
    [Signal]
    public delegate void ClosedEventHandler();

    private VBoxContainer _content = null!;
    private VBoxContainer _activeTab = null!;
    private UserSettingsManager _settings = null!;
    private PerformanceMonitor? _monitor;
    private AdaptiveGraphicsManager? _graphics;
    private HardwareCapabilityDetector? _detector;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _settings = GetTree().Root.GetNodeOrNull("/root/UserSettingsManager") as UserSettingsManager
            ?? throw new InvalidOperationException("UserSettingsManager autoload is unavailable.");
        _monitor = GetTree().Root.GetNodeOrNull("/root/PerformanceMonitor") as PerformanceMonitor;
        _graphics = GetTree().Root.GetNodeOrNull("/root/AdaptiveGraphics") as AdaptiveGraphicsManager;
        _detector = GetTree().Root.GetNodeOrNull("/root/HardwareCapabilityDetector") as HardwareCapabilityDetector;

        BuildUi();

        GD.Print("[Options] Options scene initialized.");
    }

    private void BuildUi()
    {
        _content = new VBoxContainer();
        _content.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_content);

        Button backButton = new Button();
        backButton.Text = "Volver";
        backButton.Pressed += OnBackPressed;
        _content.AddChild(backButton);

        Button graphicsTabButton = new Button();
        graphicsTabButton.Text = "Gráficas";
        graphicsTabButton.Pressed += () => ShowTab(BuildGraphicsTab());
        _content.AddChild(graphicsTabButton);

        Button audioTabButton = new Button();
        audioTabButton.Text = "Audio";
        audioTabButton.Pressed += () => ShowTab(BuildAudioTab());
        _content.AddChild(audioTabButton);

        Button controlsTabButton = new Button();
        controlsTabButton.Text = "Controles";
        controlsTabButton.Pressed += () => ShowTab(BuildControlsTab());
        _content.AddChild(controlsTabButton);

        ShowTab(BuildGraphicsTab());
    }

    private VBoxContainer BuildGraphicsTab()
    {
        VBoxContainer tab = new VBoxContainer();
        tab.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        Label qualityLabel = new Label();
        qualityLabel.Text = "Calidad gráfica";
        tab.AddChild(qualityLabel);

        foreach (PerformanceProfile profile in Enum.GetValues<PerformanceProfile>())
        {
            Button profileButton = new Button();
            profileButton.Text = profile.ToString();
            profileButton.Pressed += () => ApplyProfile(profile);
            tab.AddChild(profileButton);
        }

        Button applyRecommendedButton = new Button();
        applyRecommendedButton.Text = "Aplicar recomendación de hardware";
        applyRecommendedButton.Pressed += ApplyRecommendedProfile;
        tab.AddChild(applyRecommendedButton);

        Label qualityModeLabel = new Label();
        qualityModeLabel.Text = "Modo de calidad";
        tab.AddChild(qualityModeLabel);

        foreach (GraphicsQualityMode mode in Enum.GetValues<GraphicsQualityMode>())
        {
            Button modeButton = new Button();
            modeButton.Text = mode.ToString();
            modeButton.Pressed += () => ApplyQualityMode(mode);
            tab.AddChild(modeButton);
        }

        CheckBox vsyncCheckbox = new CheckBox();
        vsyncCheckbox.Text = "VSync";
        vsyncCheckbox.ButtonPressed = _settings.VsyncEnabled;
        vsyncCheckbox.Toggled += (bool pressed) => OnVSyncToggled(pressed);
        tab.AddChild(vsyncCheckbox);

        return tab;
    }

    private VBoxContainer BuildAudioTab()
    {
        VBoxContainer tab = new VBoxContainer();
        tab.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        Label volumeLabel = new Label();
        volumeLabel.Text = "Volumen";
        tab.AddChild(volumeLabel);

        foreach (string busName in new List<string>
        {
            "Master",
            "Music",
            "SFX",
            "ProceduralAmbience",
            "Microphone",
        })
        {
            Label busLabel = new Label();
            busLabel.Text = busName;

            HSlider slider = new HSlider
            {
                MinValue = -60.0,
                MaxValue = 0.0,
                Step = 0.5,
                Value = (double)_settings.GetBusVolumeDb(busName),
            };
            slider.ValueChanged += (double value) => OnBusVolumeChanged(busName, (float)value);
            tab.AddChild(busLabel);
            tab.AddChild(slider);

            CheckBox muteCheckbox = new CheckBox();
            muteCheckbox.Text = "Mute";
            muteCheckbox.ButtonPressed = _settings.GetBusMuted(busName);
            muteCheckbox.Toggled += (bool pressed) => OnBusMuteToggled(busName, pressed);
            tab.AddChild(muteCheckbox);
        }

        return tab;
    }

    private VBoxContainer BuildControlsTab()
    {
        VBoxContainer tab = new VBoxContainer();
        tab.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        Label sensitivityLabel = new Label();
        sensitivityLabel.Text = "Sensibilidad";
        tab.AddChild(sensitivityLabel);

        HSlider sensitivitySlider = new HSlider
        {
            MinValue = 0.1,
            MaxValue = 3.0,
            Step = 0.05,
            Value = (double)_settings.Sensitivity,
        };
        sensitivitySlider.ValueChanged += (double value) => OnSensitivityChanged((float)value);
        tab.AddChild(sensitivitySlider);

        Button invertYButton = new Button();
        invertYButton.Text = _settings.InvertY ? "Inversión Y: Activada" : "Inversión Y: Desactivada";
        invertYButton.Pressed += OnInvertYPressed;
        tab.AddChild(invertYButton);

        Label fovLabel = new Label();
        fovLabel.Text = "FOV";
        tab.AddChild(fovLabel);

        HSlider fovSlider = new HSlider
        {
            MinValue = 20.0,
            MaxValue = 120.0,
            Step = 1.0,
            Value = (double)_settings.Fov,
        };
        fovSlider.ValueChanged += (double value) => OnFovChanged((float)value);
        tab.AddChild(fovSlider);

        CheckBox subtitlesCheckbox = new CheckBox();
        subtitlesCheckbox.Text = "Subtítulos";
        subtitlesCheckbox.ButtonPressed = _settings.Subtitles;
        subtitlesCheckbox.Toggled += (bool pressed) => OnSubtitlesToggled(pressed);
        tab.AddChild(subtitlesCheckbox);

        CheckBox accessibilityCheckbox = new CheckBox();
        accessibilityCheckbox.Text = "Accesibilidad";
        accessibilityCheckbox.ButtonPressed = _settings.Accessibility;
        accessibilityCheckbox.Toggled += (bool pressed) => OnAccessibilityToggled(pressed);
        tab.AddChild(accessibilityCheckbox);

        Button saveButton = new Button();
        saveButton.Text = "Guardar";
        saveButton.Pressed += OnSavePressed;
        tab.AddChild(saveButton);

        Button resetButton = new Button();
        resetButton.Text = "Restaurar valores";
        resetButton.Pressed += OnResetPressed;
        tab.AddChild(resetButton);

        return tab;
    }

    private void ShowTab(VBoxContainer tab)
    {
        if (_activeTab != null)
        {
            _content.RemoveChild(_activeTab);
        }

        _activeTab = tab;
        _content.AddChild(tab);
    }

    private void ApplyProfile(PerformanceProfile profile)
    {
        int fps = HardwareCapabilityDetector.GetFrameRateForProfile(profile);
        GraphicsQualityMode mode = HardwareCapabilityDetector.GetQualityModeForProfile(profile);

        if (_monitor is not null)
        {
            _monitor.SetTargetFps(fps);
        }

        if (_graphics is not null)
        {
            _graphics.SetQualityMode(mode);
        }

        _settings.SetQualityMode((int)mode);
        _settings.SetFrameRateCap(fps);
        _settings.Save();
        _settings.Apply();

        GD.Print($"[Options] Performance profile applied: {profile} (fps={fps}, quality={mode}).");
    }

    private void ApplyRecommendedProfile()
    {
        _detector ??= GetTree().Root.GetNodeOrNull("/root/HardwareCapabilityDetector") as HardwareCapabilityDetector;
        if (_detector is not null)
        {
            _detector.ApplyRecommendedProfile();
            PerformanceProfile profile = _detector.RecommendedProfile;
            _settings.SetQualityMode((int)HardwareCapabilityDetector.GetQualityModeForProfile(profile));
            _settings.SetFrameRateCap(HardwareCapabilityDetector.GetFrameRateForProfile(profile));
            _settings.Save();
            GD.Print("[Options] Recommended hardware profile applied.");
        }
    }

    private void ApplyQualityMode(GraphicsQualityMode mode)
    {
        _settings.SetQualityMode((int)mode);
        _settings.Save();
        _settings.Apply();
        GD.Print($"[Options] Quality mode applied: {mode}.");
    }

    private void OnVSyncToggled(bool pressed)
    {
        _settings.SetVSyncEnabled(pressed);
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

    private void OnSensitivityChanged(float value)
    {
        _settings.SetSensitivity(value);
    }

    private void OnInvertYPressed()
    {
        bool next = !_settings.InvertY;
        _settings.SetInvertY(next);
        GD.Print($"[Options] Invert Y axis set to {next}.");
        _settings.Save();
    }

    private void OnFovChanged(float value)
    {
        _settings.SetFov(value);
    }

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
        GD.Print("[Options] User settings restored to defaults.");
    }
}
