using System;
using Godot;

namespace Convergence.UI;

[GlobalClass]
public partial class TitleScreenController : Control
{
    [Export]
    public string MainMenuScenePath { get; set; } = "res://Scenes/UI/MainMenu.tscn";

    [Export(PropertyHint.Range, "0.1,5.0,0.1")]
    public float FadeDuration { get; set; } = 1.0f;

    private bool _isTransitioning;

    public override void _Ready()
    {
        if (string.IsNullOrWhiteSpace(MainMenuScenePath) ||
            !float.IsFinite(FadeDuration) || FadeDuration <= 0.0f)
        {
            throw new InvalidOperationException("Title screen transition settings are invalid.");
        }

        Label prompt = GetNode<Label>("Prompt");
        Tween pulse = CreateTween().SetLoops();
        pulse.TweenProperty(prompt, new NodePath("modulate:a"), 0.3f, 0.75f);
        pulse.TweenProperty(prompt, new NodePath("modulate:a"), 1.0f, 0.75f);
        GD.Print("[TitleScreen] Momento cero iniciado. Presiona cualquier botón.");
    }

    public override void _Input(InputEvent @event)
    {
        if (_isTransitioning || !IsStartInput(@event))
            return;

        _isTransitioning = true;
        TransitionToMainMenu();
    }

    private async void TransitionToMainMenu()
    {
        Tween fade = CreateTween();
        fade.TweenProperty(this, new NodePath("modulate:a"), 0.0f, FadeDuration);
        await ToSignal(fade, Tween.SignalName.Finished);

        Error result = GetTree().ChangeSceneToFile(MainMenuScenePath);
        if (result == Error.Ok)
            return;

        Modulate = Colors.White;
        _isTransitioning = false;
        GD.PushError($"[TitleScreen] Could not open '{MainMenuScenePath}': {result}.");
    }

    private static bool IsStartInput(InputEvent inputEvent) =>
        inputEvent switch
        {
            InputEventKey key => key.Pressed && !key.Echo,
            InputEventMouseButton mouseButton => mouseButton.Pressed,
            InputEventJoypadButton joypadButton => joypadButton.Pressed,
            InputEventScreenTouch screenTouch => screenTouch.Pressed,
            _ => false
        };
}
