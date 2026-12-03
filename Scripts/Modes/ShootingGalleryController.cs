using System;
using System.Collections.Generic;
using Godot;
using Convergence.Core;
using Convergence.UI;
using Sinerys.Vision.Core;

namespace ConquerOfDarkness;

public partial class ShootingGalleryController : Control
{
    private const int TargetCount = 4;
    private const float SpeedRoundSeconds = 45.0f;
    private const float PrecisionRoundSeconds = 90.0f;
    private readonly List<Button> _targets = new(TargetCount);
    private readonly List<Button> _focusButtons = new();
    private readonly RandomNumberGenerator _random = new();
    private Input.MouseModeEnum _previousMouseMode;
    private Control _arena = null!;
    private Label _timerLabel = null!;
    private Label _scoreLabel = null!;
    private Label _accuracyLabel = null!;
    private Label _statusLabel = null!;
    private Label _feedbackLabel = null!;
    private Button _restartButton = null!;
    private Color _crosshairColor = Colors.White;
    private float _roundDuration = SpeedRoundSeconds;
    private float _timeRemaining = SpeedRoundSeconds;
    private int _shotsFired;
    private int _hits;
    private int _score;
    private int _streak;
    private int _bestStreak;
    private bool _roundFinished;
    private int _lastDisplayedSeconds = int.MinValue;

    public override void _Ready()
    {
        _previousMouseMode = Input.MouseMode;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _random.Randomize();
        BuildInterface();
        UiNavigation.Configure(this, _focusButtons, _targets[0]);
        CallDeferred(nameof(PositionTargets));
        GD.Print($"[ShootingGallery] Aim training ready: {TargetCount} moving targets.");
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
        int displayedSeconds = Mathf.CeilToInt(_timeRemaining);
        if (displayedSeconds != _lastDisplayedSeconds)
        {
            _lastDisplayedSeconds = displayedSeconds;
            _timerLabel.Text = $"TIME  {displayedSeconds:00}";
        }
        if (_timeRemaining <= 0.0f)
            FinishRound("TIME UP");
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseMotion)
            QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_roundFinished || !@event.IsActionPressed("fire"))
        {
            return;
        }

        _shotsFired++;
        _streak = 0;
        _feedbackLabel.Text = "MISS";
        _feedbackLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.28f, 0.3f));
        UpdateStats();
    }

    public override void _Draw()
    {
        Vector2 center = GetLocalMousePosition();
        const float radius = 11.0f;
        const float gap = 4.0f;
        DrawLine(center + new Vector2(-radius, 0), center + new Vector2(-gap, 0), _crosshairColor, 2.0f);
        DrawLine(center + new Vector2(gap, 0), center + new Vector2(radius, 0), _crosshairColor, 2.0f);
        DrawLine(center + new Vector2(0, -radius), center + new Vector2(0, -gap), _crosshairColor, 2.0f);
        DrawLine(center + new Vector2(0, gap), center + new Vector2(0, radius), _crosshairColor, 2.0f);
        DrawArc(center, 2.0f, 0.0f, Mathf.Tau, 16, _crosshairColor, 2.0f);
    }

    private void BuildInterface()
    {
        var background = new ColorRect
        {
            Color = new Color("#0A1019"),
            MouseFilter = MouseFilterEnum.Ignore
        };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        var header = new PanelContainer
        {
            AnchorLeft = 0.0f,
            AnchorRight = 1.0f,
            OffsetLeft = 24.0f,
            OffsetTop = 18.0f,
            OffsetRight = -24.0f,
            CustomMinimumSize = new Vector2(0.0f, 128.0f)
        };
        AddChild(header);
        var headerLayout = new VBoxContainer();
        headerLayout.AddThemeConstantOverride("separation", 6);
        header.AddChild(headerLayout);

        var titleRow = new HBoxContainer();
        titleRow.AddThemeConstantOverride("separation", 14);
        headerLayout.AddChild(titleRow);
        var title = new Label
        {
            Text = "SS ALLUVION  //  AIM TRAINING",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        title.AddThemeFontSizeOverride("font_size", 25);
        titleRow.AddChild(title);

        _timerLabel = new Label
        {
            Text = $"TIME  {SpeedRoundSeconds:00}",
            CustomMinimumSize = new Vector2(120.0f, 0.0f),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        titleRow.AddChild(_timerLabel);
        _restartButton = new Button { Text = "RESTART" };
        _restartButton.Pressed += () => StartRound(_roundDuration);
        titleRow.AddChild(_restartButton);
        _focusButtons.Add(_restartButton);
        Key returnKey = UserSettingsManager.Instance.GetKeyBinding("open_gallery");
        var returnButton = new Button { Text = $"RETURN  [{returnKey}]" };
        returnButton.Pressed += GlobalManager.Instance.OpenShootingGallery;
        titleRow.AddChild(returnButton);
        _focusButtons.Add(returnButton);

        var modeRow = new HBoxContainer();
        modeRow.AddThemeConstantOverride("separation", 8);
        headerLayout.AddChild(modeRow);
        Button speedMode = new() { Text = "SPEED ROUND  //  45 SEC" };
        speedMode.Pressed += () => StartRound(SpeedRoundSeconds);
        modeRow.AddChild(speedMode);
        _focusButtons.Add(speedMode);
        Button precisionMode = new() { Text = "PRECISION ROUND  //  90 SEC" };
        precisionMode.Pressed += () => StartRound(PrecisionRoundSeconds);
        modeRow.AddChild(precisionMode);
        _focusButtons.Add(precisionMode);

        _scoreLabel = new Label { Text = "SCORE 00000   |   HITS 0   |   STREAK 0" };
        modeRow.AddChild(_scoreLabel);
        _accuracyLabel = new Label { Text = "ACCURACY 0.0%  //  SHOTS 0" };
        modeRow.AddChild(_accuracyLabel);

        _arena = new Control
        {
            AnchorLeft = 0.0f,
            AnchorTop = 0.0f,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 30.0f,
            OffsetTop = 166.0f,
            OffsetRight = -30.0f,
            OffsetBottom = -68.0f
        };
        AddChild(_arena);

        for (int index = 0; index < TargetCount; index++)
        {
            Button target = CreateTarget(index + 1);
            target.Pressed += () => OnTargetHit(target);
            target.MouseEntered += () => SetCrosshairTargetState(true);
            target.MouseExited += () => SetCrosshairTargetState(false);
            _targets.Add(target);
            _arena.AddChild(target);
        }

        var footer = new HBoxContainer
        {
            AnchorLeft = 0.0f,
            AnchorTop = 1.0f,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 30.0f,
            OffsetTop = -58.0f,
            OffsetRight = -30.0f,
            OffsetBottom = -14.0f
        };
        AddChild(footer);
        _statusLabel = new Label
        {
            Text = "Hit targets as they relocate. Misses reset your streak.",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        footer.AddChild(_statusLabel);
        _feedbackLabel = new Label
        {
            Text = "READY",
            CustomMinimumSize = new Vector2(180.0f, 0.0f),
            HorizontalAlignment = HorizontalAlignment.Right
        };
        _feedbackLabel.AddThemeFontSizeOverride("font_size", 20);
        footer.AddChild(_feedbackLabel);
    }

    private static Button CreateTarget(int number)
    {
        var target = new Button
        {
            Text = $"O\n{number:00}",
            CustomMinimumSize = new Vector2(94.0f, 94.0f),
            Size = new Vector2(94.0f, 94.0f),
            FocusMode = FocusModeEnum.None
        };
        target.AddThemeFontSizeOverride("font_size", 20);
        target.AddThemeColorOverride("font_color", new Color("#D9F7FF"));
        target.AddThemeColorOverride("font_hover_color", Colors.White);
        target.AddThemeStyleboxOverride("normal", CreateTargetStyle(new Color("#142E3B"), new Color("#44C7D9")));
        target.AddThemeStyleboxOverride("hover", CreateTargetStyle(new Color("#1C5361"), Colors.White));
        target.AddThemeStyleboxOverride("pressed", CreateTargetStyle(new Color("#FF6A52"), new Color("#FFD27A")));
        return target;
    }

    private static StyleBoxFlat CreateTargetStyle(Color background, Color border)
    {
        return new StyleBoxFlat
        {
            BgColor = background,
            BorderColor = border,
            BorderWidthLeft = 3,
            BorderWidthTop = 3,
            BorderWidthRight = 3,
            BorderWidthBottom = 3,
            CornerRadiusTopLeft = 44,
            CornerRadiusTopRight = 44,
            CornerRadiusBottomLeft = 44,
            CornerRadiusBottomRight = 44
        };
    }

    private void PositionTargets()
    {
        if (_arena.Size.X <= 0.0f || _arena.Size.Y <= 0.0f)
        {
            CallDeferred(nameof(PositionTargets));
            return;
        }

        foreach (Button target in _targets)
            MoveTarget(target, false);
    }

    private void MoveTarget(Button target, bool animate)
    {
        const float targetSize = 94.0f;
        float maxX = Mathf.Max(0.0f, _arena.Size.X - targetSize);
        float maxY = Mathf.Max(0.0f, _arena.Size.Y - targetSize);
        Vector2 position = new(
            _random.RandfRange(0.0f, maxX),
            _random.RandfRange(0.0f, maxY));

        if (!animate)
        {
            target.Position = position;
            return;
        }

        var tween = CreateTween();
        tween.TweenProperty(target, "position", position, 0.12);
    }

    private void OnTargetHit(Button target)
    {
        if (_roundFinished || target.Disabled)
            return;

        _shotsFired++;
        _hits++;
        _streak++;
        _bestStreak = Math.Max(_bestStreak, _streak);
        int points = 100 + (_streak - 1) * 25;
        _score += points;
        _feedbackLabel.Text = $"+{points}  //  HIT";
        _feedbackLabel.AddThemeColorOverride("font_color", new Color("#6DFFC7"));
        target.Modulate = new Color(0.6f, 1.0f, 0.8f);
        var tween = CreateTween();
        tween.TweenProperty(target, "modulate", Colors.White, 0.1);
        MoveTarget(target, true);
        _statusLabel.Text = $"BEST STREAK {_bestStreak}  //  HIT THE MOVING TARGETS";
        UpdateStats();
    }

    private void StartRound(float duration)
    {
        _roundDuration = duration;
        _timeRemaining = duration;
        _shotsFired = 0;
        _hits = 0;
        _score = 0;
        _streak = 0;
        _bestStreak = 0;
        _roundFinished = false;
        foreach (Button target in _targets)
            target.Disabled = false;
        _lastDisplayedSeconds = Mathf.CeilToInt(duration);
        _timerLabel.Text = $"TIME  {_lastDisplayedSeconds:00}";
        _statusLabel.Text = "Round started. Hit targets as quickly and accurately as you can.";
        _feedbackLabel.Text = "READY";
        UpdateStats();
        PositionTargets();
    }

    private void FinishRound(string reason)
    {
        _roundFinished = true;
        foreach (Button target in _targets)
            target.Disabled = true;
        _statusLabel.Text =
            $"{reason}  //  SCORE {_score}  //  BEST STREAK {_bestStreak}  //  ACCURACY {GetAccuracy():0.0}%";
        _feedbackLabel.Text = "ROUND COMPLETE";
        _feedbackLabel.AddThemeColorOverride("font_color", new Color("#FFD27A"));
        GD.Print($"[ShootingGallery] {reason}: score={_score}, hits={_hits}, shots={_shotsFired}, accuracy={GetAccuracy():0.0}%.");
    }

    private void SetCrosshairTargetState(bool overTarget)
    {
        _crosshairColor = overTarget ? new Color(1.0f, 0.35f, 0.25f) : Colors.White;
        QueueRedraw();
    }

    private float GetAccuracy() =>
        _shotsFired > 0 ? 100.0f * _hits / _shotsFired : 0.0f;

    private void UpdateStats()
    {
        _scoreLabel.Text = $"SCORE {_score:D5}   |   HITS {_hits}   |   STREAK {_streak}";
        _accuracyLabel.Text = $"ACCURACY {GetAccuracy():0.0}%  //  SHOTS {_shotsFired}";
    }
}
