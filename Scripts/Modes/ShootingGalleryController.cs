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
    private const int MaximumRoundSeconds = 90;
    private static readonly string[] TimerDisplayText = CreateTimerDisplayText();
    private readonly List<TargetPiece> _targets = new(TargetCount);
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
    private Vector2 _aimPosition;

    public override void _Ready()
    {
        _previousMouseMode = Input.MouseMode;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _random.Randomize();
        BuildInterface();
        _aimPosition = GetViewportRect().Size * 0.5f;
        UiNavigation.Configure(this, _focusButtons, _restartButton);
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
            _timerLabel.Text = TimerDisplayText[Mathf.Clamp(
                displayedSeconds,
                0,
                MaximumRoundSeconds)];
        }
        if (_timeRemaining <= 0.0f)
            FinishRound("TIME UP");
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventMouseMotion)
        {
            _aimPosition = ((InputEventMouseMotion)@event).Position;
            QueueRedraw();
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_roundFinished)
            return;

        if (@event is InputEventMouseButton
            {
                ButtonIndex: MouseButton.Left,
                Pressed: true
            } mouseButton)
        {
            ResolveShot(mouseButton.Position);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event is InputEventKey { Echo: true })
            return;

        if (@event.IsActionPressed("ui_left"))
            _aimPosition.X -= 20.0f;
        else if (@event.IsActionPressed("ui_right"))
            _aimPosition.X += 20.0f;
        else if (@event.IsActionPressed("ui_up"))
            _aimPosition.Y -= 20.0f;
        else if (@event.IsActionPressed("ui_down"))
            _aimPosition.Y += 20.0f;
        else if (@event is InputEventJoypadMotion motion)
            UpdateJoypadAim(motion);

        _aimPosition = _aimPosition.Clamp(Vector2.Zero, GetViewportRect().Size);
        if (@event.IsActionPressed("fire"))
        {
            ResolveShot(_aimPosition);
            GetViewport().SetInputAsHandled();
            return;
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 center = _aimPosition;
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

        Texture2D texture = GD.Load<Texture2D>("res://Assets/Tiles/texture_08_128x128.png")
            ?? throw new InvalidOperationException("The Shooting Gallery target atlas could not be loaded.");
        var targetAtlas = new AtlasTexture
        {
            Atlas = texture,
            Region = new Rect2(Vector2.Zero, new Vector2(64.0f, 64.0f))
        };
        int[] laneByTarget = { 2, 1, 0, 2 };
        float[] laneSizes = { 64.0f, 82.0f, 104.0f };
        float[] laneSpeeds = { 0.72f, 1.0f, 1.35f };
        Color[] laneTints =
        {
            new(0.58f, 0.86f, 0.92f),
            new(0.74f, 0.96f, 0.91f),
            new(0.95f, 0.82f, 0.58f)
        };
        for (int index = 0; index < TargetCount; index++)
        {
            int lane = laneByTarget[index];
            var target = new TargetPiece();
            target.Configure(
                index + 1,
                lane,
                laneSizes[lane],
                laneSpeeds[lane],
                targetAtlas,
                laneTints[lane]);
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

    private void PositionTargets()
    {
        if (_arena.Size.X <= 0.0f || _arena.Size.Y <= 0.0f)
        {
            CallDeferred(nameof(PositionTargets));
            return;
        }

        foreach (TargetPiece target in _targets)
            MoveTarget(target, false);
    }

    private void MoveTarget(TargetPiece target, bool animate)
    {
        float maxX = Mathf.Max(0.0f, _arena.Size.X - target.Size.X);
        float maxY = Mathf.Max(0.0f, _arena.Size.Y - target.Size.Y);
        Vector2 position = new(
            _random.RandfRange(0.0f, maxX),
            _random.RandfRange(0.0f, maxY));

        if (!animate)
        {
            target.SetTravelDirection(Vector2.Zero, 0.0f);
            target.Position = position;
            return;
        }

        Vector2 travel = position - target.Position;
        float duration = 0.12f / target.RelocationSpeed;
        target.SetTravelDirection(travel, duration);
        var tween = CreateTween();
        tween.TweenProperty(target, "position", position, duration);
    }

    private void ResolveShot(Vector2 viewportPosition)
    {
        if (_roundFinished)
            return;

        _shotsFired++;
        TargetPiece? hitTarget = null;
        for (int index = _targets.Count - 1; index >= 0; index--)
        {
            TargetPiece candidate = _targets[index];
            if (candidate.ContainsViewportPoint(viewportPosition))
            {
                hitTarget = candidate;
                break;
            }
        }

        if (hitTarget is not null)
        {
            OnTargetHit(hitTarget);
            return;
        }

        _streak = 0;
        _feedbackLabel.Text = "MISS";
        _feedbackLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.28f, 0.3f));
        UpdateStats();
    }

    private void OnTargetHit(TargetPiece target)
    {
        if (_roundFinished || !target.Visible)
            return;

        _hits++;
        _streak++;
        _bestStreak = Math.Max(_bestStreak, _streak);
        int points = 100 + (_streak - 1) * 25;
        _score += points;
        _feedbackLabel.Text = $"+{points}  //  HIT";
        _feedbackLabel.AddThemeColorOverride("font_color", new Color("#6DFFC7"));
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
        foreach (TargetPiece target in _targets)
            target.Visible = true;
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
        foreach (TargetPiece target in _targets)
            target.Visible = false;
        _statusLabel.Text =
            $"{reason}  //  SCORE {_score}  //  BEST STREAK {_bestStreak}  //  ACCURACY {GetAccuracy():0.0}%";
        _feedbackLabel.Text = "ROUND COMPLETE";
        _feedbackLabel.AddThemeColorOverride("font_color", new Color("#FFD27A"));
        GD.Print($"[ShootingGallery] {reason}: score={_score}, hits={_hits}, shots={_shotsFired}, accuracy={GetAccuracy():0.0}%.");
    }

    private void UpdateJoypadAim(InputEventJoypadMotion motion)
    {
        const float axisDeadZone = 0.18f;
        const float aimStep = 12.0f;
        if (motion.Axis is JoyAxis.RightX or JoyAxis.LeftX)
        {
            if (Mathf.Abs(motion.AxisValue) > axisDeadZone)
                _aimPosition.X += motion.AxisValue * aimStep;
        }
        else if (motion.Axis is JoyAxis.RightY or JoyAxis.LeftY &&
                 Mathf.Abs(motion.AxisValue) > axisDeadZone)
        {
            _aimPosition.Y += motion.AxisValue * aimStep;
        }
    }


    private float GetAccuracy() =>
        _shotsFired > 0 ? 100.0f * _hits / _shotsFired : 0.0f;

    private static string[] CreateTimerDisplayText()
    {
        var labels = new string[MaximumRoundSeconds + 1];
        for (int seconds = 0; seconds < labels.Length; seconds++)
            labels[seconds] = $"TIME  {seconds:00}";
        return labels;
    }

    private void UpdateStats()
    {
        _scoreLabel.Text = $"SCORE {_score:D5}   |   HITS {_hits}   |   STREAK {_streak}";
        _accuracyLabel.Text = $"ACCURACY {GetAccuracy():0.0}%  //  SHOTS {_shotsFired}";
    }
}
