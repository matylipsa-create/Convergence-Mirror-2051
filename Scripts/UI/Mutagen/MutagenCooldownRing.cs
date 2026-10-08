using Godot;

namespace Sinerys.Vision.Progression.UI;

[GlobalClass]
public partial class MutagenCooldownRing : Control
{
    private const float StartAngle = -Mathf.Pi * 0.5f;
    private float _progress;

    public void SetProgress(float progress)
    {
        if (!float.IsFinite(progress))
            throw new System.ArgumentOutOfRangeException(nameof(progress));

        float clampedProgress = Mathf.Round(Mathf.Clamp(progress, 0.0f, 1.0f) * 100.0f) / 100.0f;
        if (Mathf.IsEqualApprox(_progress, clampedProgress))
            return;

        _progress = clampedProgress;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 center = Size * 0.5f;
        float radius = Mathf.Max(1.0f, Mathf.Min(Size.X, Size.Y) * 0.43f);
        DrawArc(center, radius, 0.0f, Mathf.Tau, 48, new Color(0.08f, 0.13f, 0.15f, 0.92f), 4.0f);
        if (_progress > 0.0f)
        {
            DrawArc(
                center,
                radius,
                StartAngle,
                StartAngle + Mathf.Tau * _progress,
                48,
                new Color(0.38f, 0.94f, 0.74f, 1.0f),
                4.0f);
        }
    }
}
