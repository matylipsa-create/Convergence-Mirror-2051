using System;
using System.Collections.Generic;
using Godot;
using ConquerOfDarkness;
using Sinerys.Vision.Progression.Effects;

namespace Sinerys.Vision.Progression;

[GlobalClass]
public partial class MutagenEffectController : Node
{
    private readonly Dictionary<string, MutagenEffect> _activeEffects = new(StringComparer.Ordinal);
    private PlayerController? _player;
    private MutagenSystem? _system;

    public override void _Ready()
    {
        _player = GetParent<PlayerController>();
        _system = GetNode<MutagenSystem>("/root/MutagenSystem");
        _system.MutagenActivated += OnMutagenActivated;
        _system.MutagenDeactivated += OnMutagenDeactivated;
        _system.AllyRevived += OnAllyRevived;
    }

    public override void _ExitTree()
    {
        if (_system is not null && GodotObject.IsInstanceValid(_system))
        {
            _system.MutagenActivated -= OnMutagenActivated;
            _system.MutagenDeactivated -= OnMutagenDeactivated;
            _system.AllyRevived -= OnAllyRevived;
        }

        foreach (MutagenEffect effect in _activeEffects.Values)
            effect.Remove();
        _activeEffects.Clear();
    }

    private void OnMutagenActivated(string mutagenId, int level)
    {
        if (_player is null || _system is null || _player.IsDead)
            return;

        if (_activeEffects.Remove(mutagenId, out MutagenEffect? previous))
        {
            previous.Remove();
            previous.QueueFree();
        }

        MutagenEffect effect = CreateEffect(mutagenId);
        AddChild(effect);
        effect.Apply(_player, _system, _system.GetDefinition(mutagenId).Levels[level - 1]);
        _activeEffects.Add(mutagenId, effect);
    }

    private void OnMutagenDeactivated(string mutagenId)
    {
        if (!_activeEffects.Remove(mutagenId, out MutagenEffect? effect))
            return;

        effect.Remove();
        effect.QueueFree();
    }

    private void OnAllyRevived(Node3D ally)
    {
        if (_activeEffects.TryGetValue("mutagen_regeneration", out MutagenEffect? effect) &&
            effect is RegenerationEffect regeneration &&
            ally is PlayerController player)
        {
            regeneration.HealRevivedAlly(player);
        }
    }

    private static MutagenEffect CreateEffect(string mutagenId) => mutagenId switch
    {
        "mutagen_regeneration" => new RegenerationEffect(),
        "mutagen_strength" => new StrengthEffect(),
        "mutagen_speed" => new SpeedEffect(),
        "mutagen_perception" => new PerceptionEffect(),
        "mutagen_anomaly" => new AnomalyEffect(),
        _ => throw new ArgumentOutOfRangeException(nameof(mutagenId), mutagenId, "Unknown mutagen effect.")
    };
}
