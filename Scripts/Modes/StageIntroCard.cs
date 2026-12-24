using System;
using Godot;
using Sinerys.Vision.Core;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class StageIntroCard : CanvasLayer
{
    private const float IntroDurationSeconds = 1.2f;
    private TextureRect? _backgroundLayer;
    private TextureRect? _silhouetteLayer;
    private TextureRect? _visorLayer;
    private Label? _titleLabel;
    private Tween? _activeTween;
    private SceneTransitionManager? _transitionManager;

    public override void _Ready()
    {
        Layer = 20;
        BuildCard();
        _transitionManager = SceneTransitionManager.Instance;
        _transitionManager.TransitionPhaseChanged += OnTransitionPhaseChanged;
        _transitionManager.TransitionFinished += OnTransitionFinished;
        Visible = false;
    }

    public override void _ExitTree()
    {
        if (_transitionManager is not null &&
            GodotObject.IsInstanceValid(_transitionManager))
        {
            _transitionManager.TransitionPhaseChanged -= OnTransitionPhaseChanged;
            _transitionManager.TransitionFinished -= OnTransitionFinished;
        }

        _transitionManager = null;
        _activeTween?.Kill();
        _activeTween = null;
    }

    public bool TryPlay(
        string zoneId,
        string threatId,
        string mode,
        Texture2D? background,
        Texture2D? silhouette,
        Texture2D? visor)
    {
        if (string.IsNullOrWhiteSpace(zoneId) ||
            string.IsNullOrWhiteSpace(threatId) ||
            string.IsNullOrWhiteSpace(mode))
        {
            throw new ArgumentException("Stage intro identifiers cannot be empty.");
        }

        if (background is null || silhouette is null || visor is null)
            return false;

        _backgroundLayer!.Texture = background;
        _silhouetteLayer!.Texture = silhouette;
        _visorLayer!.Texture = visor;
        _titleLabel!.Text = $"GET READY  //  {zoneId}  //  {threatId}  //  {mode}";
        Visible = true;
        _activeTween?.Kill();
        _activeTween = CreateTween();
        _activeTween.TweenInterval(IntroDurationSeconds);
        _activeTween.TweenCallback(Callable.From(() => Visible = false));
        return true;
    }

    private void BuildCard()
    {
        var root = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        AddChild(root);

        _backgroundLayer = CreateLayer(new Color(0.08f, 0.16f, 0.22f, 0.92f), 0);
        _silhouetteLayer = CreateLayer(new Color(0.15f, 0.7f, 0.78f, 0.72f), 1);
        _visorLayer = CreateLayer(new Color(0.8f, 0.98f, 1.0f, 0.92f), 2);
        root.AddChild(_backgroundLayer);
        root.AddChild(_silhouetteLayer);
        root.AddChild(_visorLayer);
        _titleLabel = new Label
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0.15f,
            AnchorTop = 0.42f,
            AnchorRight = 0.85f,
            AnchorBottom = 0.58f,
            ZIndex = 3
        };
        _titleLabel.AddThemeFontSizeOverride("font_size", 26);
        _titleLabel.AddThemeColorOverride("font_color", Colors.White);
        root.AddChild(_titleLabel);
    }

    private static TextureRect CreateLayer(Color tint, int zIndex) =>
        new()
        {
            Modulate = tint,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            ZIndex = zIndex,
            AnchorLeft = 0.5f,
            AnchorTop = 0.5f,
            AnchorRight = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -190.0f + zIndex * 12.0f,
            OffsetTop = -130.0f + zIndex * 8.0f,
            OffsetRight = 190.0f + zIndex * 12.0f,
            OffsetBottom = 130.0f + zIndex * 8.0f
        };

    private void OnTransitionPhaseChanged(string targetPath, SceneTransitionPhase phase)
    {
        _ = targetPath;
        if (phase is SceneTransitionPhase.Swapping or
            SceneTransitionPhase.FailedBeforeSwap or
            SceneTransitionPhase.FailedAfterSwap)
        {
            Dismiss();
        }
    }

    private void OnTransitionFinished(SceneTransitionResult result)
    {
        if (!result.Succeeded)
            Dismiss();
    }

    private void Dismiss()
    {
        _activeTween?.Kill();
        _activeTween = null;
        Visible = false;
    }
}
