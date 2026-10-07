using Godot;

namespace ConquerOfDarkness;

public enum MusicMood
{
    Ominous,
    Pursuit,
    Combat,
    Inferno,
    LastEmber
}

public enum AdaptiveMusicRole
{
    Foundation,
    Ostinato,
    Motif,
    Percussion
}

public enum SynthWaveform
{
    Sine,
    Triangle,
    Saw,
    Square,
    Noise,
    Kick,
    Snare,
    Cymbal
}

public readonly struct MidiNoteEvent
{
    public MidiNoteEvent(int note, float velocity, float duration, SynthWaveform waveform)
    {
        Note = note;
        Velocity = velocity;
        Duration = duration;
        Waveform = waveform;
    }

    public int Note { get; }
    public float Velocity { get; }
    public float Duration { get; }
    public SynthWaveform Waveform { get; }
}

public static class MidiGenerator
{
    private readonly struct MoodPattern
    {
        public MoodPattern(int rootNote, int tempo, int[] scale, int[] motif)
        {
            RootNote = rootNote;
            Tempo = tempo;
            Scale = scale;
            Motif = motif;
        }

        public int RootNote { get; }
        public int Tempo { get; }
        public int[] Scale { get; }
        public int[] Motif { get; }
    }

    private static readonly MoodPattern OminousPattern = new(
        38, 68, new[] { 0, 1, 3, 5, 7, 8, 10 }, new[] { 0, -1, 2, -1, 5, 3, 1, -1 });
    private static readonly MoodPattern PursuitPattern = new(
        45, 116, new[] { 0, 2, 3, 5, 7, 8, 10 }, new[] { 0, 2, 4, 2, 5, 4, 2, 1 });
    private static readonly MoodPattern CombatPattern = new(
        40, 132, new[] { 0, 2, 3, 5, 7, 8, 11 }, new[] { 0, 4, 3, 1, 5, 4, 2, 0 });
    private static readonly MoodPattern InfernoPattern = new(
        40, 156, new[] { 0, 1, 3, 5, 7, 8, 10 }, new[] { 0, 1, 4, 3, 6, 4, 2, 5 });
    private static readonly MoodPattern LastEmberPattern = new(
        41, 88, new[] { 0, 2, 3, 5, 7, 9, 10 }, new[] { 0, 2, 4, 3, 5, 4, 2, 0 });

    public static int GetTempo(MusicMood mood) => GetPattern(mood).Tempo;

    public static bool TryGenerate(
        MusicMood mood,
        AdaptiveMusicRole role,
        int step,
        float intensity,
        out MidiNoteEvent noteEvent)
    {
        MoodPattern pattern = GetPattern(mood);
        int beat = (step / 4) % 4;
        int bar = step / 16;
        int localStep = step % 16;
        intensity = Mathf.Clamp(intensity, 0.0f, 1.0f);

        switch (role)
        {
            case AdaptiveMusicRole.Foundation:
                if (localStep % 4 != 0)
                {
                    break;
                }

                int bassNote = pattern.RootNote - 12 + (beat == 2 ? 7 : 0);
                noteEvent = new MidiNoteEvent(
                    bassNote,
                    Mathf.Lerp(0.24f, 0.52f, intensity),
                    0.42f,
                    SynthWaveform.Triangle);
                return true;

            case AdaptiveMusicRole.Ostinato:
                if (!IsOstinatoHit(localStep, bar, intensity))
                {
                    break;
                }

                int degree = (beat + bar) % pattern.Scale.Length;
                noteEvent = new MidiNoteEvent(
                    pattern.RootNote + pattern.Scale[degree] + 12,
                    Mathf.Lerp(0.12f, 0.43f, intensity),
                    0.17f,
                    intensity > 0.72f ? SynthWaveform.Saw : SynthWaveform.Square);
                return true;

            case AdaptiveMusicRole.Motif:
                int motifDegree = pattern.Motif[(step / 2 + bar) % pattern.Motif.Length];
                if (localStep % 2 != 0 || motifDegree < 0)
                {
                    break;
                }

                int octave = (bar % 3 == 2 && motifDegree > 3) ? 36 : 24;
                noteEvent = new MidiNoteEvent(
                    pattern.RootNote + octave + pattern.Scale[motifDegree % pattern.Scale.Length],
                    Mathf.Lerp(0.08f, 0.3f, intensity),
                    0.32f,
                    mood == MusicMood.LastEmber ? SynthWaveform.Triangle : SynthWaveform.Saw);
                return true;

            case AdaptiveMusicRole.Percussion:
                if (TryGetPercussion(localStep, bar, intensity, out SynthWaveform drum, out float velocity))
                {
                    noteEvent = new MidiNoteEvent(
                        36,
                        velocity,
                        drum == SynthWaveform.Cymbal ? 0.32f : 0.2f,
                        drum);
                    return true;
                }

                break;
        }

        noteEvent = default;
        return false;
    }

    private static bool IsOstinatoHit(int step, int bar, float intensity)
    {
        bool baseHit = (step % 4 == 0) || (step % 8 == 6);
        bool addedHit = intensity > 0.45f && step % 8 == 3;
        bool variation = intensity > 0.78f && (step + bar) % 16 == 13;
        return baseHit || addedHit || variation;
    }

    private static bool TryGetPercussion(
        int step,
        int bar,
        float intensity,
        out SynthWaveform waveform,
        out float velocity)
    {
        if (step is 0 or 8)
        {
            waveform = SynthWaveform.Kick;
            velocity = Mathf.Lerp(0.16f, 0.48f, intensity);
            return true;
        }

        if ((step is 4 or 12) && intensity > 0.18f)
        {
            waveform = SynthWaveform.Snare;
            velocity = Mathf.Lerp(0.08f, 0.38f, intensity);
            return true;
        }

        if ((step is 2 or 6 or 10 or 14) && intensity > 0.36f)
        {
            waveform = SynthWaveform.Cymbal;
            velocity = Mathf.Lerp(0.025f, 0.16f, intensity);
            return true;
        }

        if (intensity > 0.82f && step == (bar % 2 == 0 ? 15 : 7))
        {
            waveform = SynthWaveform.Snare;
            velocity = 0.22f;
            return true;
        }

        waveform = default;
        velocity = 0.0f;
        return false;
    }

    private static MoodPattern GetPattern(MusicMood mood) => mood switch
    {
        MusicMood.Ominous => OminousPattern,
        MusicMood.Pursuit => PursuitPattern,
        MusicMood.Combat => CombatPattern,
        MusicMood.Inferno => InfernoPattern,
        MusicMood.LastEmber => LastEmberPattern,
        _ => throw new System.ArgumentOutOfRangeException(nameof(mood), mood, "Unknown music mood.")
    };
}
