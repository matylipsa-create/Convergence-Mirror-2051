using Godot;

namespace ConquerOfDarkness;

public enum SynerisObservationKind
{
    Input,
    BiometricTag,
    WorldEvent
}

public readonly struct SynerisObservation
{
    public SynerisObservationKind Kind { get; }
    public StringName Tag { get; }
    public float Intensity { get; }
    public Vector3 Position { get; }

    public SynerisObservation(
        SynerisObservationKind kind,
        StringName tag,
        float intensity,
        Vector3 position)
    {
        Kind = kind;
        Tag = tag;
        Intensity = Mathf.Clamp(intensity, 0.0f, 1.0f);
        Position = position;
    }
}
