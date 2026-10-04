using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class SynerisAnchor : Node
{
    public void PublishInput(StringName action, float strength, Vector3 direction)
    {
        Publish(new SynerisObservation(
            SynerisObservationKind.Input, action, strength, direction));
    }

    public void PublishBiometricTag(StringName tag, float intensity)
    {
        Publish(new SynerisObservation(
            SynerisObservationKind.BiometricTag, tag, intensity, Vector3.Zero));
    }

    public void PublishWorldEvent(StringName eventTag, float intensity, Vector3 position)
    {
        Publish(new SynerisObservation(
            SynerisObservationKind.WorldEvent, eventTag, intensity, position));
    }

    private static void Publish(in SynerisObservation observation)
    {
        Orchestrator? orchestrator = Orchestrator.Instance;
        if (orchestrator is null || !GodotObject.IsInstanceValid(orchestrator))
        {
            GD.PushError("SynerisAnchor cannot publish because the Orchestrator is unavailable.");
            return;
        }

        orchestrator.SubmitObservation(observation);
    }
}
