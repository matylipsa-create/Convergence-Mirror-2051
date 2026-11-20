using System;
using Godot;

namespace Convergence.UI;

[GlobalClass]
public partial class HordeScoreboardController : Control
{
    private Label? _scoreLabel;
    private Label? _lastKillLabel;
    private Label? _hitsLabel;
    private Tween? _scoreTween;
    private int _score;

    public override void _Ready()
    {
        BuildScoreboard();
    }

    public void UpdateScore(int score, string lastKill, int hits)
    {
        if (score < 0 || hits < 0 || string.IsNullOrWhiteSpace(lastKill))
            throw new ArgumentOutOfRangeException(nameof(score), "Scoreboard values are invalid.");
        if (_scoreLabel is null || _lastKillLabel is null || _hitsLabel is null)
            throw new InvalidOperationException("Horde scoreboard is not ready.");

        bool scoreChanged = score != _score;
        _score = score;
        _scoreLabel.Text = $"SCORE  {score:D6}";
        _lastKillLabel.Text = $"LAST KILL  //  {lastKill.ToUpperInvariant()}";
        _hitsLabel.Text = $"PARRIES  {hits:D2}";
        if (!scoreChanged)
            return;

        _scoreTween?.Kill();
        _scoreTween = CreateTween();
        _scoreLabel.Scale = Vector2.One;
        _scoreTween.TweenProperty(_scoreLabel, "scale", new Vector2(1.12f, 1.12f), 0.08f);
        _scoreTween.TweenProperty(_scoreLabel, "scale", Vector2.One, 0.14f);
    }

    private void BuildScoreboard()
    {
        var layout = new VBoxContainer();
        layout.AddThemeConstantOverride("separation", 4);
        AddChild(layout);
        _scoreLabel = new Label { Text = "SCORE  000000" };
        _scoreLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.76f, 0.24f));
        _scoreLabel.AddThemeFontSizeOverride("font_size", 24);
        layout.AddChild(_scoreLabel);
        _lastKillLabel = new Label
        {
            Text = "LAST KILL  //  --",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        _lastKillLabel.AddThemeColorOverride("font_color", new Color(0.96f, 0.31f, 0.42f));
        _lastKillLabel.AddThemeFontSizeOverride("font_size", 14);
        layout.AddChild(_lastKillLabel);
        _hitsLabel = new Label { Text = "PARRIES  00" };
        _hitsLabel.AddThemeColorOverride("font_color", new Color(0.35f, 0.91f, 0.83f));
        layout.AddChild(_hitsLabel);
    }
}
