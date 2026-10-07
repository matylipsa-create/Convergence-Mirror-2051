using Godot;

namespace ConquerOfDarkness;

public partial class AdaptiveMusicLayer : Node
{
    [Export]
    public AdaptiveMusicRole Role { get; set; }

    private SynthEngine? _synth;
    private MusicMood _mood;
    private float _intensity;
    private float _stepAccumulator;
    private int _step;

    public override void _Ready()
    {
        _synth = GetNodeOrNull<SynthEngine>("../SynthEngine")
            ?? throw new System.InvalidOperationException("AdaptiveMusicLayer requires a sibling SynthEngine.");
    }

    public void SetMood(MusicMood mood)
    {
        _mood = mood;
    }

    public void SetIntensity(float intensity)
    {
        _intensity = Mathf.Clamp(intensity, 0.0f, 1.0f);
    }

    public override void _Process(double delta)
    {
        if (_synth is null || !GodotObject.IsInstanceValid(_synth))
        {
            return;
        }

        float stepsPerSecond = MidiGenerator.GetTempo(_mood) / 60.0f * 4.0f;
        _stepAccumulator += (float)delta * stepsPerSecond;
        while (_stepAccumulator >= 1.0f)
        {
            _stepAccumulator -= 1.0f;
            if (MidiGenerator.TryGenerate(_mood, Role, _step, _intensity, out MidiNoteEvent noteEvent))
            {
                _synth.Trigger(noteEvent);
            }

            _step++;
        }
    }
}
