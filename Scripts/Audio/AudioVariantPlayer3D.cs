using System;
using Godot;

namespace Convergence.Audio;

[GlobalClass]
public partial class AudioVariantPlayer3D : Node3D
{
    [Export]
    public Godot.Collections.Array<AudioStream> Streams { get; set; } = new();

    [Export(PropertyHint.Range, "1,8,1")]
    public int VoiceCount { get; set; } = 4;

    private AudioStreamPlayer3D[] _voices = Array.Empty<AudioStreamPlayer3D>();
    private readonly RandomNumberGenerator _random = new();
    private int _nextVoice;

    public override void _Ready()
    {
        if (Streams.Count == 0)
            throw new InvalidOperationException("At least one audio variant is required.");
        if (VoiceCount is < 1 or > 8)
            throw new InvalidOperationException("Audio voice count must be between 1 and 8.");

        _random.Randomize();
        _voices = new AudioStreamPlayer3D[VoiceCount];
        for (int index = 0; index < _voices.Length; index++)
        {
            var voice = new AudioStreamPlayer3D
            {
                Name = $"Voice{index + 1}",
                Bus = "SFX",
                VolumeDb = -6.0f,
                UnitSize = 8.0f,
                MaxDistance = 60.0f
            };
            AddChild(voice);
            _voices[index] = voice;
        }
    }

    public void PlayRandom()
    {
        if (_voices.Length == 0 || Streams.Count == 0)
            throw new InvalidOperationException("Audio variants were used before initialization.");

        AudioStream stream = Streams[_random.RandiRange(0, Streams.Count - 1)]
            ?? throw new InvalidOperationException("Audio variant entries cannot be null.");
        AudioStreamPlayer3D voice = _voices[_nextVoice];
        _nextVoice = (_nextVoice + 1) % _voices.Length;
        voice.Stream = stream;
        voice.Play();
    }
}
