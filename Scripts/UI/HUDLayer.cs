using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class HUDLayer : CanvasLayer
{
    [Export]
    public NodePath TensionLabelPath { get; set; } = new("Overlay/Margin/VBox/TensionValue");

    [Export]
    public NodePath PointsLabelPath { get; set; } = new("Overlay/Margin/VBox/PointsValue");

    [Export]
    public NodePath ScrapLabelPath { get; set; } = new("Overlay/Margin/VBox/ScrapValue");

    [Export]
    public NodePath ShelterPanelPath { get; set; } = new("ShelterManagementPanel");

    private Label? _tensionLabel;
    private Label? _pointsLabel;
    private Label? _scrapLabel;
    private Orchestrator? _orchestrator;
    private ShelterManagementPanel? _shelterPanel;
    private bool _restoreCapturedMouse;

    public override void _Ready()
    {
        _tensionLabel = GetNodeOrNull<Label>(TensionLabelPath);
        _pointsLabel = GetNodeOrNull<Label>(PointsLabelPath);
        _scrapLabel = GetNodeOrNull<Label>(ScrapLabelPath);
        _shelterPanel = GetNodeOrNull<ShelterManagementPanel>(ShelterPanelPath);

        if (_tensionLabel is null ||
            _pointsLabel is null ||
            _scrapLabel is null ||
            _shelterPanel is null)
        {
            throw new InvalidOperationException(
                "HUDLayer requires valid combat labels and a shelter management panel.");
        }

        _shelterPanel.Closed += OnShelterClosed;
        _orchestrator = GetNodeOrNull<Orchestrator>("/root/Orchestrator");
        if (_orchestrator is null)
        {
            throw new InvalidOperationException(
                "Orchestrator Autoload was not found at /root/Orchestrator.");
        }

        _orchestrator.CrisisTensionChanged += OnCrisisTensionChanged;
        _orchestrator.PointsChanged += OnPointsChanged;

        OnCrisisTensionChanged(_orchestrator.CrisisTension);
        OnPointsChanged(_orchestrator.Points, _orchestrator.Scrap);
    }

    public override void _ExitTree()
    {
        if (_shelterPanel is not null && GodotObject.IsInstanceValid(_shelterPanel))
        {
            _shelterPanel.Closed -= OnShelterClosed;
        }

        if (_orchestrator is null || !GodotObject.IsInstanceValid(_orchestrator))
        {
            return;
        }

        _orchestrator.CrisisTensionChanged -= OnCrisisTensionChanged;
        _orchestrator.PointsChanged -= OnPointsChanged;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key ||
            !key.Pressed ||
            key.Echo ||
            key.Keycode != Key.B ||
            _shelterPanel is null)
        {
            return;
        }

        if (_shelterPanel.Visible)
        {
            _shelterPanel.Close();
            return;
        }

        _restoreCapturedMouse = Input.MouseMode == Input.MouseModeEnum.Captured;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _shelterPanel.Open();
        GetViewport().SetInputAsHandled();
    }

    private void OnShelterClosed()
    {
        if (_restoreCapturedMouse)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }

        _restoreCapturedMouse = false;
    }

    private void OnCrisisTensionChanged(float value)
    {
        if (_tensionLabel is not null)
        {
            _tensionLabel.Text = $"TENSION  {value:P0}";
        }
    }

    private void OnPointsChanged(int points, int scrap)
    {
        if (_pointsLabel is not null)
        {
            _pointsLabel.Text = $"POINTS   {points}";
        }

        if (_scrapLabel is not null)
        {
            _scrapLabel.Text = $"SCRAP    {scrap}";
        }
    }
}
