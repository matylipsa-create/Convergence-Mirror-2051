using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class TemporalField : Area3D
{
    [Export(PropertyHint.Range, "0.05,1.0,0.05")]
    public float AffectedTimeScale { get; set; } = 0.25f;

    [Export(PropertyHint.Range, "0.1,30.0,0.1")]
    public float Duration { get; set; } = 3.0f;

    private readonly List<ITemporalAffectable> _affected = new();
    private readonly List<ulong> _affectedIds = new();
    private float _remainingDuration;
    private float _refreshTimer;

    public override void _Ready()
    {
        Monitoring = true;
        BodyEntered += OnBodyEntered;
        BodyExited += OnBodyExited;
        _remainingDuration = Mathf.Max(0.1f, Duration);
    }

    public override void _ExitTree()
    {
        BodyEntered -= OnBodyEntered;
        BodyExited -= OnBodyExited;
        ClearAffected();
    }

    public override void _Process(double delta)
    {
        _remainingDuration -= (float)delta;
        if (_remainingDuration <= 0.0f)
        {
            QueueFree();
            return;
        }

        _refreshTimer -= (float)delta;
        if (_refreshTimer > 0.0f)
        {
            return;
        }

        _refreshTimer = 0.1f;
        for (int i = _affected.Count - 1; i >= 0; i--)
        {
            if (_affected[i] is not GodotObject godotObject ||
                !GodotObject.IsInstanceValid(godotObject))
            {
                _affected.RemoveAt(i);
                _affectedIds.RemoveAt(i);
                continue;
            }

            _affected[i].SetTemporalScale(GetInstanceId(), AffectedTimeScale);
        }
    }

    private void OnBodyEntered(Node3D body)
    {
        if (body is not ITemporalAffectable affectable)
        {
            return;
        }

        ulong instanceId = body.GetInstanceId();
        for (int i = 0; i < _affectedIds.Count; i++)
        {
            if (_affectedIds[i] == instanceId)
            {
                return;
            }
        }

        _affected.Add(affectable);
        _affectedIds.Add(instanceId);
        affectable.SetTemporalScale(GetInstanceId(), AffectedTimeScale);
    }

    private void OnBodyExited(Node3D body)
    {
        ulong instanceId = body.GetInstanceId();
        for (int i = _affectedIds.Count - 1; i >= 0; i--)
        {
            if (_affectedIds[i] != instanceId)
            {
                continue;
            }

            if (body is ITemporalAffectable affectable &&
                GodotObject.IsInstanceValid(body))
            {
                affectable.RemoveTemporalScale(GetInstanceId());
            }

            _affected.RemoveAt(i);
            _affectedIds.RemoveAt(i);
            return;
        }
    }

    private void ClearAffected()
    {
        for (int i = 0; i < _affected.Count; i++)
        {
            if (_affected[i] is GodotObject godotObject &&
                GodotObject.IsInstanceValid(godotObject))
            {
                _affected[i].RemoveTemporalScale(GetInstanceId());
            }
        }

        _affected.Clear();
        _affectedIds.Clear();
    }
}
