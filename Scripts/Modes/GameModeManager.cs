using Godot;

namespace ConquerOfDarkness;

public enum GameMode
{
    Campaign,
    HordeSurvival,
    OpenWorldPvPvPvE
}

[GlobalClass]
public partial class GameModeManager : Node
{
    [Signal]
    public delegate void ModeChangedEventHandler(GameMode mode);

    [Export]
    public GameMode InitialMode { get; set; } = GameMode.HordeSurvival;

    public GameMode CurrentMode { get; private set; }
    private bool _hasMode;

    public override void _Ready()
    {
        SetMode(InitialMode);
    }

    public void SetMode(GameMode mode)
    {
        if (!System.Enum.IsDefined(mode))
        {
            throw new System.ArgumentOutOfRangeException(nameof(mode));
        }

        if (_hasMode && CurrentMode == mode)
        {
            return;
        }

        CurrentMode = mode;
        _hasMode = true;
        EmitSignal(SignalName.ModeChanged, (int)mode);
        Orchestrator.Instance?.RaiseGameEvent(
            new StringName($"game.mode.{mode}"), Variant.From((int)mode));
    }
}
