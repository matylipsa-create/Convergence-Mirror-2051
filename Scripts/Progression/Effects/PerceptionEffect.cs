using System.Collections.Generic;
using Godot;
using ConquerOfDarkness;

namespace Sinerys.Vision.Progression.Effects;

[GlobalClass]
public partial class PerceptionEffect : MutagenEffect
{
    private readonly List<Node> _markedEnemies = new();
    private readonly Dictionary<Node3D, bool> _originalVisibility = new();
    private HUDLayer? _hud;

    protected override string GetMutagenId() => "mutagen_perception";

    protected override void OnApply()
    {
        _hud = Player.GetTree().GetFirstNodeInGroup("HUDLayer") as HUDLayer;
        if (_hud is null)
            GD.PushWarning("Perception mutagen is active without a HUDLayer; Mantis overlay cannot be shown.");
        else
            _hud.SetMantisVisionEnabled(Level.SeeInvisible || Level.MarkEnemies);

        foreach (Node enemy in Player.GetTree().GetNodesInGroup("Enemies"))
        {
            if (enemy is not Node3D enemy3D ||
                Player.GlobalPosition.DistanceTo(enemy3D.GlobalPosition) > Level.Radius)
            {
                continue;
            }

            if (!enemy.IsInGroup("MutagenMarked"))
            {
                enemy.AddToGroup("MutagenMarked");
                _markedEnemies.Add(enemy);
            }

            bool isInvisible = enemy.IsInGroup("Invisible") ||
                enemy.GetMeta("is_invisible", false).AsBool();
            if (isInvisible && !enemy3D.Visible)
            {
                _originalVisibility[enemy3D] = false;
                enemy3D.Visible = true;
            }
        }
    }

    protected override void OnRemove()
    {
        foreach (Node enemy in _markedEnemies)
        {
            if (GodotObject.IsInstanceValid(enemy))
                enemy.RemoveFromGroup("MutagenMarked");
        }
        _markedEnemies.Clear();
        foreach ((Node3D enemy, bool wasVisible) in _originalVisibility)
        {
            if (GodotObject.IsInstanceValid(enemy))
                enemy.Visible = wasVisible;
        }
        _originalVisibility.Clear();
        _hud?.SetMantisVisionEnabled(false);
        _hud = null;
    }
}
