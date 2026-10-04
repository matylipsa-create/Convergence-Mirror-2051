using Godot;

namespace ConquerOfDarkness;

public static class TemporalScaleState
{
    private static float _scale = 1.0f;

    public static float Scale
    {
        get => _scale;
        set
        {
            if (!float.IsFinite(value) || value <= 0.0f)
            {
                throw new System.ArgumentOutOfRangeException(nameof(value));
            }

            _scale = value;
        }
    }

    public static float GetEffectiveTimeScale(Vector3 position)
    {
        return Mathf.Clamp(Scale * TemporalField.ScaleAt(position), 0.1f, 5.0f);
    }
}
