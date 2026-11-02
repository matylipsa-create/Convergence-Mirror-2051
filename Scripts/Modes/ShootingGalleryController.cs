using Godot;

namespace ConquerOfDarkness;

public partial class ShootingGalleryController : Control
{
    private const int TargetCount = 5;
    private const float RoundDurationSeconds = 60.0f;
    private readonly Button[] _targets = new Button[TargetCount];
    private Input.MouseModeEnum _previousMouseMode;
    private Label _timerLabel = null!;
    private Label _statusLabel = null!;
    private float _timeRemaining = RoundDurationSeconds;
    private int _targetsDestroyed;
    private bool _roundFinished;

    public override void _Ready()
    {
        _previousMouseMode = Input.MouseMode;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        BuildInterface();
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
            return;

        _roundFinished = true;
        SetTargetsEnabled(false);
        _statusLabel.Text = $"TIME UP - {_targetsDestroyed}/{TargetCount} targets";
        GD.Print($"[ShootingGallery] Time up. Targets destroyed: {_targetsDestroyed}/{TargetCount}.");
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
                FocusMode = FocusModeEnum.None
            };
            target.Pressed += () => OnTargetDestroyed(target);
            _targets[index] = target;
            targets.AddChild(target);
        }

        _statusLabel = new Label
        {
            Text = "Click all five targets. Press G to return.",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        layout.AddChild(_statusLabel);
    }

    private void OnTargetDestroyed(Button target)
    {
        if (_roundFinished || target.Disabled)
            return;

        target.Disabled = true;
        _targetsDestroyed++;
        GD.Print($"[ShootingGallery] Target destroyed. {_targetsDestroyed}/{TargetCount}.");

        if (_targetsDestroyed < TargetCount)
        {
            _statusLabel.Text = $"TARGETS {_targetsDestroyed}/{TargetCount} - Press G to return";
            return;
        }

        _roundFinished = true;
        SetTargetsEnabled(false);
        _statusLabel.Text = "COMPLETE - Press G to return.";
        GD.Print("[ShootingGallery] Complete.");
    }

    private void SetTargetsEnabled(bool enabled)
    {
        foreach (Button target in _targets)
            target.Disabled = !enabled;
    }
}
