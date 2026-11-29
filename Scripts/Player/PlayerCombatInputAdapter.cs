using Godot;

namespace ConquerOfDarkness;

[System.Flags]
internal enum PlayerCombatInputIntent : byte
{
    None = 0,
    Fire = 1 << 0,
    Harpoon = 1 << 1,
    CycleHarpoonMode = 1 << 2,
    Parry = 1 << 3
}

internal static class PlayerCombatInputAdapter
{
    public static PlayerCombatInputIntent Translate(
        InputEvent inputEvent,
        StringName harpoonAction,
        StringName harpoonModeAction,
        StringName parryAction)
    {
        PlayerCombatInputIntent intents = PlayerCombatInputIntent.None;
        if (inputEvent.IsActionPressed("fire") || inputEvent.IsActionPressed("attack"))
            intents |= PlayerCombatInputIntent.Fire;

        if (inputEvent is InputEventKey { Echo: true })
            return intents;

        if (inputEvent.IsActionPressed(harpoonAction))
            intents |= PlayerCombatInputIntent.Harpoon;
        if (inputEvent.IsActionPressed(harpoonModeAction))
            intents |= PlayerCombatInputIntent.CycleHarpoonMode;
        if (inputEvent.IsActionPressed(parryAction))
            intents |= PlayerCombatInputIntent.Parry;

        return intents;
    }
}
