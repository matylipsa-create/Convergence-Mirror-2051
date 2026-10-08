using System;
using Godot;
using ConquerOfDarkness;
using Sinerys.Vision.Progression;

namespace Sinerys.Vision.Progression.Effects;

public abstract partial class MutagenEffect : Node
{
    protected PlayerController Player { get; private set; } = null!;
    protected MutagenSystem System { get; private set; } = null!;
    protected MutagenLevelDefinition Level { get; private set; } = null!;
    protected SubMutagenDefinition? SubMutagen { get; private set; }

    private bool _applied;

    public void Apply(
        PlayerController player,
        MutagenSystem system,
        MutagenLevelDefinition level)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(system);
        ArgumentNullException.ThrowIfNull(level);
        if (_applied)
            throw new InvalidOperationException("Mutagen effect is already applied.");

        Player = player;
        System = system;
        Level = level;
        string subMutagenId = system.GetEquippedSubMutagen(GetMutagenId());
        if (subMutagenId.Length > 0 &&
            system.GetCatalog().TryGetSubMutagen(subMutagenId, out SubMutagenDefinition subMutagen))
        {
            SubMutagen = subMutagen;
        }

        _applied = true;
        SetProcess(true);
        OnApply();
    }

    public void Remove()
    {
        if (!_applied)
            return;

        SetProcess(false);
        OnRemove();
        _applied = false;
    }

    protected abstract string GetMutagenId();
    protected virtual void OnApply() { }
    protected virtual void OnRemove() { }

    protected float GetModifier(string key, float fallback = 0.0f)
    {
        if (SubMutagen is null ||
            !SubMutagen.Modifiers.TryGetValue(key, out float value) ||
            !float.IsFinite(value))
        {
            return fallback;
        }

        return value;
    }
}
