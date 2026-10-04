using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class TemporalField : Area3D
{
    private static readonly List<TemporalField> ActiveFields = new();

    [Export(PropertyHint.Range, "0.05,1.0,0.05")]
    public float AffectedTimeScale { get; set; } = 0.25f;

    [Export(PropertyHint.Range, "0.1,30.0,0.1")]
    public float Duration { get; set; } = 3.0f;

    private float _remainingDuration;

    public override void _Ready()
    {
        Monitoring = true;
        AddToGroup("TemporalFields");
        ActiveFields.Add(this);
        _remainingDuration = Mathf.Max(0.1f, Duration);
    }

    public override void _ExitTree()
    {
        ActiveFields.Remove(this);
    }

    public override void _Process(double delta)
    {
        _remainingDuration -= (float)delta;
        if (_remainingDuration <= 0.0f)
        {
            QueueFree();
        }
    }

    public static float ScaleAt(Vector3 position)
    {
        if (ActiveFields.Count == 0)
        {
            return 1.0f;
        }

        PhysicsPointQueryParameters3D query = new()
        {
            Position = position,
            CollisionMask = uint.MaxValue,
            CollideWithAreas = true,
            CollideWithBodies = false
        };
        Godot.Collections.Array<Godot.Collections.Dictionary> results =
            ActiveFields[0].GetWorld3D().DirectSpaceState.IntersectPoint(query);
        HashSet<ulong> matchedFields = new();
        float scale = 1.0f;

        foreach (Godot.Collections.Dictionary result in results)
        {
            if (!result.TryGetValue("collider", out Variant colliderVariant) ||
                colliderVariant.AsGodotObject() is not Node collider)
            {
                continue;
            }

            for (Node? current = collider; current is not null; current = current.GetParent())
            {
                if (current is not TemporalField field ||
                    !GodotObject.IsInstanceValid(field))
                {
                    continue;
                }

                ulong fieldId = field.GetInstanceId();
                if (matchedFields.Add(fieldId))
                {
                    scale *= Mathf.Max(0.01f, field.AffectedTimeScale);
                }

                break;
            }
        }

        return scale;
    }
}
