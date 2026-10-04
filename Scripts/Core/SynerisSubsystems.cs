using Godot;

namespace ConquerOfDarkness;

public sealed class TensionManager
{
    public float Value { get; private set; }

    public float ApplyObservation(in SynerisObservation observation)
    {
        float contribution = observation.Kind switch
        {
            SynerisObservationKind.Input => observation.Intensity * 0.002f,
            SynerisObservationKind.BiometricTag => observation.Intensity * 0.04f,
            SynerisObservationKind.WorldEvent => observation.Intensity * 0.08f,
            _ => 0.0f
        };

        Value = Mathf.Clamp(Value + contribution, 0.0f, 1.0f);
        return Value;
    }

    public void SetValue(float value)
    {
        Value = Mathf.Clamp(value, 0.0f, 1.0f);
    }
}

public sealed class EvolisEthics
{
    private static readonly StringName DilemmaTag = new("ethics.dilemma");

    public int DilemmaCount { get; private set; }

    public bool Observe(in SynerisObservation observation)
    {
        if (observation.Kind != SynerisObservationKind.WorldEvent ||
            observation.Tag != DilemmaTag)
        {
            return false;
        }

        DilemmaCount++;
        return true;
    }
}

public sealed class SocialField
{
    private static readonly StringName ResistanceTag = new("faction.resistance");
    private static readonly StringName ScavengerTag = new("faction.scavenger");

    public float ResistanceInfluence { get; private set; }
    public float ScavengerInfluence { get; private set; }

    public void Observe(in SynerisObservation observation)
    {
        if (observation.Kind != SynerisObservationKind.WorldEvent)
        {
            return;
        }

        if (observation.Tag == ResistanceTag)
        {
            ResistanceInfluence = Mathf.Clamp(
                ResistanceInfluence + observation.Intensity, -1.0f, 1.0f);
        }
        else if (observation.Tag == ScavengerTag)
        {
            ScavengerInfluence = Mathf.Clamp(
                ScavengerInfluence + observation.Intensity, -1.0f, 1.0f);
        }
    }
}

public sealed class WorldMemory
{
    private const int Capacity = 32;
    private readonly StringName[] _eventTags = new StringName[Capacity];
    private int _nextIndex;

    public void Remember(in SynerisObservation observation)
    {
        if (observation.Kind != SynerisObservationKind.WorldEvent)
        {
            return;
        }

        _eventTags[_nextIndex] = observation.Tag;
        _nextIndex = (_nextIndex + 1) % Capacity;
    }

    public bool HasRemembered(StringName eventTag)
    {
        for (int i = 0; i < _eventTags.Length; i++)
        {
            if (_eventTags[i] == eventTag)
            {
                return true;
            }
        }

        return false;
    }
}

public sealed class WorldResponder
{
    public int RecommendedConcurrentThreats(float tension)
    {
        return 1 + Mathf.FloorToInt(Mathf.Clamp(tension, 0.0f, 1.0f) * 7.0f);
    }

    public float RecommendedSpawnInterval(float tension)
    {
        return Mathf.Lerp(8.0f, 1.25f, Mathf.Clamp(tension, 0.0f, 1.0f));
    }
}
