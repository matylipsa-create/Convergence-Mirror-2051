using Godot;
using System.Collections.Generic;
using Convergence.UI;

namespace ConquerOfDarkness;

public partial class ShootingGalleryController : Control
{
    private const int TargetCount = 5;
    private const float RoundDurationSeconds = 60.0f;
    private readonly Button[] _targets = new Button[TargetCount];
    private readonly List<Button> _focusButtons = new();
    private Input.MouseModeEnum _previousMouseMode;
    private Label _timerLabel = null!;
    private Label _statusLabel = null!;
    private Label _accuracyLabel = null!;
    private Color _crosshairColor = Colors.White;
    private float _timeRemaining = RoundDurationSeconds;
    private int _targetsDestroyed;
    private int _shotsFired;
    private int _hits;
    private bool _roundFinished;

    public override void _Ready()
    {
        _previousMouseMode = Input.MouseMode;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildInterface();
        UiNavigation.Configure(this, _focusButtons, _targets[0]);
        GD.Print($"[ShootingGallery] ONLINE - {RoundDurationSeconds:0}s to destroy {TargetCount} targets.");
    }

    public override void _ExitTree()
    {
        Input.MouseMode = _previousMouseMode;
    }

    public override void _Process(double delta)
    {
        if (_roundFinished)
            return;

        _timeRemaining = Mathf.Max(0.0f, _timeRemaining - (float)delta);
        _timerLabel.Text = $"TIME  {Mathf.CeilToInt(_timeRemaining):00}";
        if (_timeRemaining > 0.0f)
        {
            QueueRedraw();
            return;
        }

        _roundFinished = true;
        SetTargetsEnabled(false);
        _statusLabel.Text = $"TIME UP - {_targetsDestroyed}/{TargetCount} targets | {GetAccuracy():0.0}%";
        UpdateAccuracyLabel();
        GD.Print($"[ShootingGallery] Time up. Targets destroyed: {_targetsDestroyed}/{TargetCount}; accuracy={GetAccuracy():0.0}%.");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_roundFinished || @event is not InputEventMouseButton
            { Pressed: true, ButtonIndex: MouseButton.Left })
            return;

        _shotsFired++;
        UpdateAccuracyLabel();
    }

    public override void _Draw()
    {
        Vector2 center = GetGlobalMousePosition();
        float radius = 11.0f;
        float gap = 4.0f;
        DrawLine(center + new Vector2(-radius, 0), center + new Vector2(-gap, 0), _crosshairColor, 2.0f);
        DrawLine(center + new Vector2(gap, 0), center + new Vector2(radius, 0), _crosshairColor, 2.0f);
        DrawLine(center + new Vector2(0, -radius), center + new Vector2(0, -gap), _crosshairColor, 2.0f);
        DrawLine(center + new Vector2(0, gap), center + new Vector2(0, radius), _crosshairColor, 2.0f);
        DrawArc(center, 2.0f, 0, Mathf.Tau, 16, _crosshairColor, 2.0f);
    }

    private void BuildInterface()
    {
        var background = new ColorRect
        {
            Color = new Color("#10131C"),
            MouseFilter = MouseFilterEnum.Ignore
        };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var layout = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(700, 420),
            Alignment = BoxContainer.AlignmentMode.Center
        };
        layout.AddThemeConstantOverride("separation", 20);
        center.AddChild(layout);

        var title = new Label
        {
            Text = "SHOOTING GALLERY",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 32);
        layout.AddChild(title);

        _timerLabel = new Label
        {
            Text = $"TIME  {RoundDurationSeconds:00}",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _timerLabel.AddThemeFontSizeOverride("font_size", 24);
        layout.AddChild(_timerLabel);

        _accuracyLabel = new Label
        {
            Text = "PRECISION  0.0%  //  0/0",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        layout.AddChild(_accuracyLabel);

        var targets = new GridContainer { Columns = 3 };
        targets.AddThemeConstantOverride("h_separation", 16);
        targets.AddThemeConstantOverride("v_separation", 16);
        layout.AddChild(targets);

        for (int index = 0; index < TargetCount; index++)
        {
            int targetNumber = index + 1;
            var target = new Button
            {
                Text = $"TARGET {targetNumber}",
                CustomMinimumSize = new Vector2(190, 100),
                FocusMode = FocusModeEnum.All
            };
            target.Pressed += () => OnTargetDestroyed(target);
            target.MouseEntered += () => SetCrosshairTargetState(true);
            target.MouseExited += () => SetCrosshairTargetState(false);
            _targets[index] = target;
            _focusButtons.Add(target);
            targets.AddChild(target);
        }

        _statusLabel = new Label
        {
            Text = "Click all five targets. Press G to return.",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        layout.AddChild(_statusLabel);
    }

    private void SetCrosshairTargetState(bool overTarget)
    {
        _crosshairColor = overTarget ? new Color(1.0f, 0.18f, 0.2f) : Colors.White;
        QueueRedraw();
    }

    private void OnTargetDestroyed(Button target)
    {
        if (_roundFinished || target.Disabled)
            return;

        _shotsFired++;
        _hits++;
        target.Disabled = true;
        _targetsDestroyed++;
        UpdateAccuracyLabel();
        GD.Print($"[ShootingGallery] Target destroyed. {_targetsDestroyed}/{TargetCount}.");

        if (_targetsDestroyed < TargetCount)
        {
            _statusLabel.Text = $"TARGETS {_targetsDestroyed}/{TargetCount} - Press G to return";
            return;
        }

        _roundFinished = true;
        SetTargetsEnabled(false);
        _statusLabel.Text = $"COMPLETE - PRECISION {GetAccuracy():0.0}%";
        GD.Print($"[ShootingGallery] Complete. Accuracy={GetAccuracy():0.0}%.");
    }

    private float GetAccuracy() =>
        _shotsFired > 0 ? 100.0f * _hits / _shotsFired : 0.0f;

    private void UpdateAccuracyLabel() =>
        _accuracyLabel.Text = $"PRECISION  {GetAccuracy():0.0}%  //  {_hits}/{_shotsFired}";

    private void SetTargetsEnabled(bool enabled)
    {
        foreach (Button target in _targets)
            target.Disabled = !enabled;
    }
}
