using Convergence.Audio;
using Convergence.Core;
using Godot;

namespace ConquerOfDarkness;

public partial class ProceduralAudioTestRunner : Node
{
    private int _failures;
    private int _cases;

    public override void _Ready()
    {
        AIOrchestrator orchestrator = AIOrchestrator.Instance
            ?? throw new System.InvalidOperationException("AIOrchestrator was not initialized.");
        ProceduralAudioDirector director = orchestrator.GetNode<ProceduralAudioDirector>(
            "ProceduralAudioDirector");
        AudioStreamPlayer player = director.GetNode<AudioStreamPlayer>("ProceduralAudioOutput");

        int busIndex = AudioServer.GetBusIndex("ProceduralAmbience");
        Assert(busIndex >= 0, "The dedicated procedural ambience bus is missing.");
        Assert(player.Playing, "The procedural audio generator is not playing.");
        Assert(player.Stream is AudioStreamGenerator, "The procedural stream generator is missing.");

        if (busIndex >= 0)
        {
            Assert(
                AudioServer.GetBusEffect(busIndex, 0) is AudioEffectLowPassFilter,
                "The procedural ambience bus does not start with a low-pass filter.");
            Assert(
                AudioServer.GetBusEffect(busIndex, 1) is AudioEffectReverb,
                "The procedural ambience bus is missing reverb.");
        }

        director.SynapseProcess(0.25, new GlobalTelemetry { CurrentTensionLevel = 0.0f });
        AudioEffectLowPassFilter? lowPass = busIndex >= 0
            ? AudioServer.GetBusEffect(busIndex, 0) as AudioEffectLowPassFilter
            : null;
        float calmCutoff = lowPass?.CutoffHz ?? 0.0f;
        float calmVolume = player.VolumeDb;

        director.SynapseProcess(0.25, new GlobalTelemetry { CurrentTensionLevel = 1.0f });
        Assert(
            lowPass is not null && lowPass.CutoffHz < calmCutoff,
            "The low-pass filter did not reduce its cutoff as tension increased.");
        Assert(
            player.VolumeDb > calmVolume,
            "Procedural ambience volume did not rise with tension.");

        GD.Print($"Procedural audio tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases={_cases}.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Assert(bool condition, string message)
    {
        _cases++;
        if (condition)
            return;

        _failures++;
        GD.PushError(message);
    }
}
