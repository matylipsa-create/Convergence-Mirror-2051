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

    private Label? _tensionLabel;
    private Label? _pointsLabel;
    private Label? _scrapLabel;
    private Orchestrator? _orchestrator;

    public override void _Ready()
    {
        _tensionLabel = GetNodeOrNull<Label>(TensionLabelPath);
        _pointsLabel = GetNodeOrNull<Label>(PointsLabelPath);
        _scrapLabel = GetNodeOrNull<Label>(ScrapLabelPath);

        if (_tensionLabel is null || _pointsLabel is null || _scrapLabel is null)
        {
            throw new InvalidOperationException(
                "HUDLayer requires valid tension, points, and scrap Label node paths.");
        }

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
        if (_orchestrator is null || !GodotObject.IsInstanceValid(_orchestrator))
        {
            return;
        }

        _orchestrator.CrisisTensionChanged -= OnCrisisTensionChanged;
        _orchestrator.PointsChanged -= OnPointsChanged;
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
