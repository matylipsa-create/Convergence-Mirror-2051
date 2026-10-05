using Godot;

namespace ConquerOfDarkness.UI;

[Tool]
public partial class RadarWidget : Control
{
    private static readonly Color RadarColor = new(0.25f, 0.85f, 0.68f, 0.8f);
    private static readonly Color BlipColor = new(1.0f, 0.43f, 0.28f, 0.95f);

    public override void _Draw()
    {
        float radius = Mathf.Min(Size.X, Size.Y) * 0.5f - 2.0f;
        if (radius <= 0.0f)
        {
            return;
        }

        Vector2 center = Size * 0.5f;
        DrawCircle(center, radius, new Color(0.02f, 0.08f, 0.08f, 0.75f));

        for (int ring = 1; ring <= 3; ring++)
        {
            DrawArc(center, radius * ring / 3.0f, 0.0f, Mathf.Tau, 48, RadarColor, 1.0f);
        }

        DrawLine(new Vector2(center.X, center.Y - radius), new Vector2(center.X, center.Y + radius), RadarColor);
        DrawLine(new Vector2(center.X - radius, center.Y), new Vector2(center.X + radius, center.Y), RadarColor);
        DrawCircle(center, 3.0f, new Color(0.55f, 1.0f, 0.58f));
        DrawCircle(center + new Vector2(radius * 0.4f, -radius * 0.32f), 2.5f, BlipColor);
        DrawCircle(center + new Vector2(-radius * 0.52f, radius * 0.18f), 2.0f, BlipColor);
    }
}
