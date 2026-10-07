using System;
using Godot;

namespace ConquerOfDarkness;

public partial class SynthEngine : Node
{
    private const int VoiceCount = 16;
    private const float MixRate = 44100.0f;
    private const float TwoPi = MathF.PI * 2.0f;

    private struct Voice
    {
        public float Phase;
        public float Frequency;
        public float Velocity;
        public float Age;
        public float Duration;
        public SynthWaveform Waveform;
        public bool Active;
    }

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float MasterGain { get; set; } = 0.24f;

    private readonly Voice[] _voices = new Voice[VoiceCount];
    private AudioStreamPlayer? _player;
    private AudioStreamGeneratorPlayback? _playback;
    private int _nextVoice;
    private uint _noiseState = 0x6D2B79F5;

    public override void _Ready()
    {
        if (MasterGain < 0.0f || MasterGain > 1.0f)
        {
            throw new InvalidOperationException("SynthEngine MasterGain must be in the range 0..1.");
        }

        _player = new AudioStreamPlayer
        {
            Name = "ProceduralMusicOutput",
            Bus = "Master",
            Stream = new AudioStreamGenerator
            {
                MixRate = MixRate,
                BufferLength = 0.12f
            },
            VolumeDb = 0.0f
        };
        AddChild(_player);
        _player.Play();
        _playback = _player.GetStreamPlayback() as AudioStreamGeneratorPlayback
            ?? throw new InvalidOperationException("Godot failed to create the procedural audio playback.");
    }

    public void Trigger(in MidiNoteEvent noteEvent)
    {
        if (noteEvent.Note < 0 || noteEvent.Note > 127 ||
            noteEvent.Velocity < 0.0f || noteEvent.Duration <= 0.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(noteEvent), "Synth note event is outside the supported range.");
        }

        ref Voice voice = ref _voices[_nextVoice];
        _nextVoice = (_nextVoice + 1) % _voices.Length;
        voice.Phase = 0.0f;
        voice.Frequency = 440.0f * MathF.Pow(2.0f, (noteEvent.Note - 69) / 12.0f);
        voice.Velocity = noteEvent.Velocity;
        voice.Age = 0.0f;
        voice.Duration = noteEvent.Duration;
        voice.Waveform = noteEvent.Waveform;
        voice.Active = true;
    }

    public override void _ExitTree()
    {
        _player?.Stop();
        _playback = null;
        _player = null;
    }

    public override void _Process(double delta)
    {
        if (_playback is null || !GodotObject.IsInstanceValid(_playback))
        {
            return;
        }

        int frames = _playback.GetFramesAvailable();
        for (int frame = 0; frame < frames; frame++)
        {
            float sample = 0.0f;
            for (int index = 0; index < _voices.Length; index++)
            {
                ref Voice voice = ref _voices[index];
                if (!voice.Active)
                {
                    continue;
                }

                float envelope = GetEnvelope(voice.Age, voice.Duration);
                sample += GetWaveSample(ref voice) * voice.Velocity * envelope;
                voice.Age += 1.0f / MixRate;
                if (voice.Age >= voice.Duration)
                {
                    voice.Active = false;
                }
            }

            sample = Math.Clamp(sample * MasterGain, -0.92f, 0.92f);
            _playback.PushFrame(new Vector2(sample, sample));
        }
    }

    private float GetWaveSample(ref Voice voice)
    {
        float frequency = voice.Waveform == SynthWaveform.Kick
            ? voice.Frequency * MathF.Exp(-voice.Age * 18.0f)
            : voice.Frequency;
        voice.Phase += TwoPi * frequency / MixRate;
        if (voice.Phase >= TwoPi)
        {
            voice.Phase -= TwoPi;
        }

        return voice.Waveform switch
        {
            SynthWaveform.Sine or SynthWaveform.Kick => MathF.Sin(voice.Phase),
            SynthWaveform.Triangle => 1.0f - 4.0f * MathF.Abs(
                MathF.Round(voice.Phase / TwoPi) - voice.Phase / TwoPi),
            SynthWaveform.Saw => 2.0f * (voice.Phase / TwoPi) - 1.0f,
            SynthWaveform.Square => voice.Phase < MathF.PI ? 0.65f : -0.65f,
            SynthWaveform.Noise or SynthWaveform.Snare or SynthWaveform.Cymbal => NextNoise(),
            _ => 0.0f
        };
    }

    private static float GetEnvelope(float age, float duration)
    {
        float attack = Mathf.Clamp(age / 0.008f, 0.0f, 1.0f);
        float releaseStart = duration * 0.72f;
        float release = age <= releaseStart
            ? 1.0f
            : Mathf.Clamp((duration - age) / Math.Max(0.01f, duration - releaseStart), 0.0f, 1.0f);
        return attack * release;
    }

    private float NextNoise()
    {
        _noiseState ^= _noiseState << 13;
        _noiseState ^= _noiseState >> 17;
        _noiseState ^= _noiseState << 5;
        return (_noiseState / (float)uint.MaxValue) * 2.0f - 1.0f;
    }
}
