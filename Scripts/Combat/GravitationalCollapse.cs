using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class GravitationalCollapse : Area3D
{
    [Export(PropertyHint.Range, "1.0,200.0,1.0")]
    public float PullStrength { get; set; } = 18.0f;

    [Export(PropertyHint.Range, "0.1,30.0,0.1")]
    public float Duration { get; set; } = 2.5f;

    [Export(PropertyHint.Range, "0.01,1.0,0.01")]
    public float UpdateInterval { get; set; } = 0.1f;

    private readonly List<Node3D> _bodies = new();
    private float _remaining;
    private float _updateTimer;

    public override void _Ready()
    {
        Monitoring = true;
        BodyEntered += OnBodyEntered;
        BodyExited += OnBodyExited;
        _remaining = Mathf.Max(0.1f, Duration);
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
        BodyExited -= OnBodyExited;
        _bodies.Clear();
    }

    public override void _PhysicsProcess(double delta)
    {
        _remaining -= (float)delta;
        if (_remaining <= 0.0f)
        {
            QueueFree();
            return;
        }

        _updateTimer -= (float)delta;
        if (_updateTimer > 0.0f)
        {
            return;
        }

        float step = Mathf.Max(0.02f, UpdateInterval);
        _updateTimer = step;
        Vector3 center = GlobalPosition;
        for (int i = _bodies.Count - 1; i >= 0; i--)
        {
            Node3D body = _bodies[i];
            if (!GodotObject.IsInstanceValid(body))
            {
                _bodies.RemoveAt(i);
                continue;
            }

            Vector3 direction = center - body.GlobalPosition;
            float distanceSquared = direction.LengthSquared();
            if (distanceSquared <= 0.01f)
            {
                continue;
            }

            direction /= Mathf.Sqrt(distanceSquared);
            Vector3 impulse = direction * PullStrength * step;
            if (body is MobileEntityController mobile)
            {
                mobile.ApplyImpulse(impulse);
            }
            else if (body is EnemyController enemy)
            {
                enemy.ApplyImpulse(impulse);
            }
        }
    }

    private void OnBodyEntered(Node3D body)
    {
        if (body is MobileEntityController or EnemyController)
        {
            if (!_bodies.Contains(body))
            {
                _bodies.Add(body);
            }
        }
    }

    private void OnBodyExited(Node3D body)
    {
        _bodies.Remove(body);
    }
}
