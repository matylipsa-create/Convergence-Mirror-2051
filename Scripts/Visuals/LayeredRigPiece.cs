using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class LayeredRigPiece : Node2D
{
    [Export]
    public Texture2D? Atlas { get; set; }

    [Export]
    public Rect2 AtlasRegion { get; set; } = new(Vector2.Zero, new Vector2(1.0f, 1.0f));

    [Export]
    public Vector2 Pivot { get; set; }

    [Export]
    public int LayerZIndex { get; set; }

    [Export(PropertyHint.Range, "0.0,2.0,0.01")]
    public float ParallaxFactor { get; set; } = 1.0f;

    private Sprite2D? _sprite;
    private Vector2 _baseOffset;
    private Vector2 _targetOffset;
    private float _targetRotation;
    private float _targetScale = 1.0f;
    private Color _targetModulate = Colors.White;

    public override void _Ready()
    {
        Texture2D atlas = Atlas
            ?? throw new InvalidOperationException($"{nameof(LayeredRigPiece)} requires an atlas texture.");
        if (AtlasRegion.Size.X <= 0.0f || AtlasRegion.Size.Y <= 0.0f ||
            !float.IsFinite(ParallaxFactor) || ParallaxFactor < 0.0f)
        {
            throw new InvalidOperationException($"{nameof(LayeredRigPiece)} has invalid region or parallax data.");
        }

        var region = new AtlasTexture
        {
            Atlas = atlas,
            Region = AtlasRegion
        };
        _sprite = new Sprite2D
        {
            Texture = region,
            Offset = new Vector2(
                AtlasRegion.Size.X * 0.5f - Pivot.X,
                AtlasRegion.Size.Y * 0.5f - Pivot.Y),
            ZIndex = LayerZIndex
        };
        AddChild(_sprite);
        _baseOffset = _sprite.Position;
        SetProcess(false);
    }

    public void SetCombatReaction(bool parry, bool hitstop, bool isFase2, Vector2 impulse)
    {
        if (!float.IsFinite(impulse.X) || !float.IsFinite(impulse.Y))
            throw new ArgumentOutOfRangeException(nameof(impulse));

        _targetOffset = _baseOffset +
            impulse * ParallaxFactor +
            (parry ? new Vector2(0.0f, -3.0f) : Vector2.Zero) +
            (hitstop ? new Vector2(0.0f, 1.5f) : Vector2.Zero);
        _targetRotation = parry ? -0.035f : 0.0f;
        _targetScale = hitstop ? 0.98f : isFase2 ? 1.04f : 1.0f;
        _targetModulate = isFase2
            ? new Color(0.72f, 0.96f, 1.0f)
            : parry ? new Color(1.0f, 0.88f, 0.63f) : Colors.White;
        SetProcess(true);
    }

    public override void _Process(double delta)
    {
        Sprite2D sprite = _sprite
            ?? throw new InvalidOperationException($"{nameof(LayeredRigPiece)} was not initialized.");
        float blend = 1.0f - Mathf.Exp(-18.0f * (float)delta);
        sprite.Position = sprite.Position.Lerp(_targetOffset, blend);
        sprite.Rotation = Mathf.Lerp(sprite.Rotation, _targetRotation, blend);
        sprite.Scale = sprite.Scale.Lerp(Vector2.One * _targetScale, blend);
        sprite.Modulate = sprite.Modulate.Lerp(_targetModulate, blend);

        if ((sprite.Position - _targetOffset).LengthSquared() < 0.0025f &&
            Mathf.Abs(sprite.Rotation - _targetRotation) < 0.001f &&
            Mathf.Abs(sprite.Scale.X - _targetScale) < 0.001f &&
            sprite.Modulate.IsEqualApprox(_targetModulate))
        {
            sprite.Position = _targetOffset;
            sprite.Rotation = _targetRotation;
            sprite.Scale = Vector2.One * _targetScale;
            sprite.Modulate = _targetModulate;
            SetProcess(false);
        }
    }
}
