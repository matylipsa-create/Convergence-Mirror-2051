using Godot;

namespace Convergence.UI;

[GlobalClass]
public partial class TitleScreenBackdrop : Control
{
    private const int PointCount = 72;
    private readonly Vector2[] _basePoints = new Vector2[PointCount];
    private float _time;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var random = new RandomNumberGenerator { Seed = 2051 };
        for (int index = 0; index < _basePoints.Length; index++)
        {
            _basePoints[index] = new Vector2(random.Randf(), random.Randf());
        }
    }

    public override void _Process(double delta)
    {
        _time += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 canvasSize = Size;
        var points = new Vector2[_basePoints.Length];
        for (int index = 0; index < points.Length; index++)
        {
            Vector2 normalized = _basePoints[index];
            float drift = Mathf.Sin(_time * 0.35f + index * 0.71f) * 0.012f;
            points[index] = new Vector2(
                (normalized.X + drift) * canvasSize.X,
                (normalized.Y + Mathf.Cos(_time * 0.28f + index) * 0.008f) * canvasSize.Y);
        }

        for (int first = 0; first < points.Length; first++)
        {
            for (int second = first + 1; second < points.Length; second++)
            {
                if (points[first].DistanceSquaredTo(points[second]) > 78.0f * 78.0f)
                    continue;

                float pulse = 0.035f + (Mathf.Sin(_time * 1.2f + first * 0.4f) + 1.0f) * 0.025f;
                DrawLine(points[first], points[second], new Color(0.18f, 0.72f, 0.78f, pulse), 1.0f);
            }

            float pointPulse = 0.25f + (Mathf.Sin(_time * 1.8f + first * 0.63f) + 1.0f) * 0.22f;
            DrawCircle(points[first], first % 9 == 0 ? 2.4f : 1.3f,
                new Color(0.48f, 0.87f, 0.88f, pointPulse));
        }
    }
}
