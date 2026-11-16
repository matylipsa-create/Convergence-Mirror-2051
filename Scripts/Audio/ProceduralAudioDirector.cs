using System;
using Convergence.Core;
using Godot;

namespace Convergence.Audio;

public partial class ProceduralAudioDirector : Node, ISynapseAgent
{
    private const string OutputBusName = "ProceduralAmbience";
    private const float MixRate = 44100.0f;
    private const float CalmCutoffHz = 8000.0f;
    private const float TenseCutoffHz = 800.0f;
    private const float BrownNoiseStep = 0.02f;
    private const float BrownNoiseDamping = 1.02f;
    private const float OutputGain = 0.16f;
    private const float FilterResponse = 5.0f;

    private AudioStreamPlayer? _player;
    private AudioStreamGeneratorPlayback? _playback;
    private AudioEffectLowPassFilter? _lowPass;
    private AudioEffectReverb? _reverb;
    private float _brownNoise;
    private float _cutoffHz = CalmCutoffHz;
    private uint _noiseState = 0xA341316C;

    public string AgentName => "Procedural_Audio_Director";
    public AgentBias Bias => AgentBias.Immersion;
    public bool IsActive { get; set; } = true;

    public void InitializeSynapse()
    {
        int busIndex = AudioServer.GetBusIndex(OutputBusName);
        if (busIndex < 0)
            throw new InvalidOperationException($"Required audio bus '{OutputBusName}' is missing.");

        if (AudioServer.GetBusEffectCount(busIndex) < 2)
            throw new InvalidOperationException(
                $"Audio bus '{OutputBusName}' must have low-pass and reverb effects.");

        _lowPass = AudioServer.GetBusEffect(busIndex, 0) as AudioEffectLowPassFilter
            ?? throw new InvalidOperationException(
                $"Audio bus '{OutputBusName}' does not start with a low-pass filter.");
        _reverb = AudioServer.GetBusEffect(busIndex, 1) as AudioEffectReverb
            ?? throw new InvalidOperationException(
                $"Audio bus '{OutputBusName}' does not contain a reverb effect.");

        _player = new AudioStreamPlayer
        {
            Name = "ProceduralAudioOutput",
            Bus = OutputBusName,
            VolumeDb = -24.0f,
            Stream = new AudioStreamGenerator
            {
                MixRate = MixRate,
                BufferLength = 0.25f
            }
        };
        AddChild(_player);
        _player.Play();
        _playback = _player.GetStreamPlayback() as AudioStreamGeneratorPlayback
            ?? throw new InvalidOperationException(
                "Godot failed to create procedural ambience playback.");

        GD.Print("[ProceduralAudio] Brown/white-noise ambience initialized.");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        ArgumentNullException.ThrowIfNull(telemetry);
        if (!double.IsFinite(delta) || delta < 0.0)
            throw new ArgumentOutOfRangeException(nameof(delta));
        if (_playback is null || _player is null || _lowPass is null || _reverb is null)
            throw new InvalidOperationException("Procedural audio was processed before initialization.");
        if (!GodotObject.IsInstanceValid(_playback) || !GodotObject.IsInstanceValid(_player))
            throw new InvalidOperationException("Procedural audio playback is no longer available.");

        float tension = Mathf.Clamp(telemetry.CurrentTensionLevel, 0.0f, 1.0f);
        float transition = 1.0f - MathF.Exp(-FilterResponse * (float)delta);
        _cutoffHz = Mathf.Lerp(_cutoffHz, Mathf.Lerp(CalmCutoffHz, TenseCutoffHz, tension), transition);
        _lowPass.CutoffHz = _cutoffHz;
        _reverb.Wet = Mathf.Lerp(0.12f, 0.28f, tension);
        _player.VolumeDb = Mathf.Lerp(-24.0f, -14.0f, tension);

        int frames = _playback.GetFramesAvailable();
        float whiteMix = tension * 0.5f;
        for (int frame = 0; frame < frames; frame++)
        {
            float whiteNoise = NextWhiteNoise();
            _brownNoise = (_brownNoise + BrownNoiseStep * whiteNoise) / BrownNoiseDamping;
            float sample = Mathf.Lerp(_brownNoise, whiteNoise, whiteMix) * OutputGain;
            sample = Mathf.Clamp(sample, -0.2f, 0.2f);
            _playback.PushFrame(new Vector2(sample, sample));
        }
    }

    public void ShutdownSynapse()
    {
        if (_player is not null && GodotObject.IsInstanceValid(_player))
        {
            _player.Stop();
            _player.QueueFree();
        }

        _playback = null;
        _player = null;
        _lowPass = null;
        _reverb = null;
    }

    private float NextWhiteNoise()
    {
        _noiseState ^= _noiseState << 13;
        _noiseState ^= _noiseState >> 17;
        _noiseState ^= _noiseState << 5;
        return (_noiseState / (float)uint.MaxValue) * 2.0f - 1.0f;
    }
}
