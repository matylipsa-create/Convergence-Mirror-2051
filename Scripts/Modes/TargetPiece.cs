using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class TargetPiece : Control
{
    private readonly TextureRect[] _layers = new TextureRect[3];
    private Texture2D? _atlasRegion;
    private Label? _numberLabel;
    private Vector2 _travelDirection;
    private float _travelDuration;
    private float _travelRemaining;

    public int TargetId { get; private set; }
    public int DepthLane { get; private set; }
    public float RelocationSpeed { get; private set; }

    public void Configure(
        int targetId,
        int depthLane,
        float size,
        float relocationSpeed,
        Texture2D atlasRegion,
        Color tint)
    {
        if (targetId <= 0 || depthLane is < 0 or > 2 ||
            !float.IsFinite(size) || size <= 0.0f ||
            !float.IsFinite(relocationSpeed) || relocationSpeed <= 0.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(targetId), "Gallery target data is invalid.");
        }

        ArgumentNullException.ThrowIfNull(atlasRegion);
        if (IsInsideTree())
            throw new InvalidOperationException("Gallery target data must be set before the piece enters the tree.");

        TargetId = targetId;
        DepthLane = depthLane;
        RelocationSpeed = relocationSpeed;
        _atlasRegion = atlasRegion;
        Size = new Vector2(size, size);
        CustomMinimumSize = Size;
        Modulate = tint;
        ZIndex = depthLane;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Ready()
    {
        Texture2D atlasRegion = _atlasRegion
            ?? throw new InvalidOperationException("TargetPiece must be configured before it enters the tree.");

        for (int index = 0; index < _layers.Length; index++)
        {
            var layer = new TextureRect
            {
                Texture = atlasRegion,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore,
                Modulate = index switch
                {
                    0 => new Color(0.35f, 0.95f, 1.0f, 0.28f),
                    1 => new Color(0.62f, 1.0f, 0.95f, 0.58f),
                    _ => Colors.White
                },
                ZIndex = index
            };
            layer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            AddChild(layer);
            _layers[index] = layer;
        }

        _numberLabel = new Label
        {
            Text = TargetId.ToString("00"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = MouseFilterEnum.Ignore,
            ZIndex = 4
        };
        _numberLabel.AddThemeFontSizeOverride("font_size", 16);
        AddChild(_numberLabel);
        SetProcess(false);
    }

    public bool ContainsViewportPoint(Vector2 point) =>
        Visible && GetGlobalRect().HasPoint(point);

    public void SetTravelDirection(Vector2 direction, float durationSeconds)
    {
        if (!float.IsFinite(durationSeconds) || durationSeconds < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));

        _travelDirection = direction.LengthSquared() > 0.0001f
            ? direction.Normalized()
            : Vector2.Zero;
        _travelDuration = durationSeconds;
        _travelRemaining = _travelDirection == Vector2.Zero ? 0.0f : durationSeconds;
        SetProcess(
            _travelRemaining > 0.0f ||
            _layers[2].Position.LengthSquared() >= 0.0025f);
    }

    public override void _Process(double delta)
    {
        _travelRemaining = Mathf.Max(0.0f, _travelRemaining - (float)delta);
        float progress = _travelDuration > 0.0f
            ? 1.0f - _travelRemaining / _travelDuration
            : 1.0f;
        float parallax = Mathf.Sin(progress * Mathf.Pi);
        float blend = 1.0f - Mathf.Exp(-12.0f * (float)delta);
        for (int index = 0; index < _layers.Length; index++)
        {
            Vector2 targetOffset = _travelDirection * (index * 1.5f * parallax);
            _layers[index].Position = _layers[index].Position.Lerp(targetOffset, blend);
        }

        if (_travelRemaining <= 0.0f &&
            _layers[2].Position.LengthSquared() < 0.0025f)
        {
            _travelDirection = Vector2.Zero;
            SetProcess(false);
        }
    }
}
