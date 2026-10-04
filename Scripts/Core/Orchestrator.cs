using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class Orchestrator : Node
{
    [Signal]
    public delegate void CrisisTensionChangedEventHandler(float value);

    [Signal]
    public delegate void PointsChangedEventHandler(int points, int scrap);

    [Signal]
    public delegate void GameEventRaisedEventHandler(StringName eventName, Variant payload);

    private static readonly StringName CrisisTensionParameter = new("crisis_tension");
    private readonly List<ShaderMaterial> _tensionMaterials = new();
    private float _crisisTension;
    private int _points;
    private int _scrap;
    private SynerisDaemon? _daemon;
    private SynerisDirector? _director;
    private CampaignDirector? _campaign;

    public static Orchestrator? Instance { get; private set; }

    public float CrisisTension => _crisisTension;
    public int Points => _points;
    public int Scrap => _scrap;
    public SynerisDirector? Director => _director;
    public CampaignDirector? Campaign => _campaign;

    public override void _Ready()
    {
        _daemon = GetNodeOrNull<SynerisDaemon>("SynerisDaemon");
        _director = GetNodeOrNull<SynerisDirector>("SynerisDirector");
        _campaign = GetNodeOrNull<CampaignDirector>("CampaignDirector");

        if (_daemon is null || _director is null || _campaign is null)
        {
            throw new InvalidOperationException(
                "Orchestrator requires SynerisDaemon, SynerisDirector, and CampaignDirector child nodes.");
        }

        _director.Bind(this);
        _daemon.Bind(_director);
    }

    public override void _EnterTree()
    {
        if (Instance is not null && Instance != this)
        {
            throw new InvalidOperationException(
                "Only one Orchestrator may exist. Register it as a single Autoload.");
        }

        Instance = this;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
        {
            Instance = null;
        }

        _tensionMaterials.Clear();
    }

    public void SetCrisisTension(float value)
    {
        float clampedValue = Mathf.Clamp(value, 0.0f, 1.0f);
        if (Mathf.IsEqualApprox(_crisisTension, clampedValue))
        {
            return;
        }

        _crisisTension = clampedValue;
        _director?.Tension.SetValue(_crisisTension);
        ApplyTensionToMaterials();
        EmitSignal(SignalName.CrisisTensionChanged, _crisisTension);
    }

    public bool SubmitObservation(in SynerisObservation observation)
    {
        if (_daemon is null || !GodotObject.IsInstanceValid(_daemon))
        {
            GD.PushError("Orchestrator cannot submit a Syneris observation before initialization.");
            return false;
        }

        return _daemon.Enqueue(observation);
    }

    public void RegisterTensionMaterial(ShaderMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);

        if (!GodotObject.IsInstanceValid(material))
        {
            throw new ArgumentException("The shader material is no longer valid.", nameof(material));
        }

        for (int i = 0; i < _tensionMaterials.Count; i++)
        {
            if (_tensionMaterials[i] == material)
            {
                material.SetShaderParameter(CrisisTensionParameter, _crisisTension);
                return;
            }
        }

        _tensionMaterials.Add(material);
        material.SetShaderParameter(CrisisTensionParameter, _crisisTension);
    }

    public void UnregisterTensionMaterial(ShaderMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);

        for (int i = _tensionMaterials.Count - 1; i >= 0; i--)
        {
            if (_tensionMaterials[i] == material)
            {
                _tensionMaterials.RemoveAt(i);
            }
        }
    }

    public void AddPoints(int pointsDelta, int scrapDelta = 0)
    {
        int newPoints = checked(_points + pointsDelta);
        int newScrap = checked(_scrap + scrapDelta);

        if (newPoints < 0 || newScrap < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pointsDelta), "Points and scrap totals cannot be negative.");
        }

        if (newPoints == _points && newScrap == _scrap)
        {
            return;
        }

        _points = newPoints;
        _scrap = newScrap;
        EmitSignal(SignalName.PointsChanged, _points, _scrap);
    }

    public void RaiseGameEvent(StringName eventName, Variant payload)
    {
        if (eventName.IsEmpty)
        {
            throw new ArgumentException("Game event name cannot be empty.", nameof(eventName));
        }

        EmitSignal(SignalName.GameEventRaised, eventName, payload);
    }

    private void ApplyTensionToMaterials()
    {
        for (int i = _tensionMaterials.Count - 1; i >= 0; i--)
        {
            ShaderMaterial material = _tensionMaterials[i];
            if (!GodotObject.IsInstanceValid(material))
            {
                _tensionMaterials.RemoveAt(i);
                continue;
            }

            material.SetShaderParameter(CrisisTensionParameter, _crisisTension);
        }
    }
}
