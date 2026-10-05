using System;
using System.Collections.Generic;
using ConquerOfDarkness.Campaign;
using ConquerOfDarkness.Narrative;
using ConquerOfDarkness.Social;
using ConquerOfDarkness.World;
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

    public RadioCodecManager? RadioCodec { get; private set; }
    public CampRecruitmentAndTrainingDirector? RecruitmentDirector { get; private set; }
    public RegionalMutatorRegistry? RegionalMutators { get; private set; }
    public FactionConsequencesResolver? FactionConsequences { get; private set; }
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

        BindCampaignSystems(_campaign);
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

        if (RadioCodec is not null)
        {
            string status = _crisisTension switch
            {
                >= 0.85f => "Critical breach escalation",
                >= 0.60f => "High threat response",
                >= 0.35f => "Tactical tension escalation",
                _ => "Stable patrol state"
            };

            RadioCodec.QueueBroadcast("Command", $"Threat level adjusted to {status}.", "regional_alert");
        }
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

    public void BindCampaignSystems(CampaignDirector campaign)
    {
        _campaign = campaign;

        if (RadioCodec is null)
        {
            RadioCodec = GetNodeOrNull<RadioCodecManager>("RadioCodecManager") ?? new RadioCodecManager();
            if (!HasNode("RadioCodecManager"))
            {
                AddChild(RadioCodec);
                RadioCodec.Name = "RadioCodecManager";
            }
        }

        if (RecruitmentDirector is null)
        {
            RecruitmentDirector = GetNodeOrNull<CampRecruitmentAndTrainingDirector>("CampRecruitmentAndTrainingDirector") ?? new CampRecruitmentAndTrainingDirector();
            if (!HasNode("CampRecruitmentAndTrainingDirector"))
            {
                AddChild(RecruitmentDirector);
                RecruitmentDirector.Name = "CampRecruitmentAndTrainingDirector";
            }
        }

        if (RegionalMutators is null)
        {
            RegionalMutators = GetNodeOrNull<RegionalMutatorRegistry>("RegionalMutatorRegistry") ?? new RegionalMutatorRegistry();
            if (!HasNode("RegionalMutatorRegistry"))
            {
                AddChild(RegionalMutators);
                RegionalMutators.Name = "RegionalMutatorRegistry";
            }
        }

        if (FactionConsequences is null)
        {
            FactionConsequences = GetNodeOrNull<FactionConsequencesResolver>("FactionConsequencesResolver") ?? new FactionConsequencesResolver();
            if (!HasNode("FactionConsequencesResolver"))
            {
                AddChild(FactionConsequences);
                FactionConsequences.Name = "FactionConsequencesResolver";
            }
        }

        ConnectRealtimeSignals();
    }

    public void NotifyMissionOutcome(string regionId, float horizonDistortion, float scarcity, float morale)
    {
        if (RegionalMutators is not null)
        {
            RegionalMutatorRegistry.RegionProfile profile = RegionalMutators.GetRegionProfile(regionId);
            string route = profile.RegionName;

            if (RadioCodec is not null)
            {
                RadioCodec.QueueBroadcast("Intel", $"Regional scan complete for {route}. Horizon drift: {profile.HorizonDistortionFactor:F2}.", "route_update");
            }
        }

        if (FactionConsequences is not null)
        {
            string consequence = FactionConsequences.ResolveConsequence(horizonDistortion, scarcity, morale);
            if (RadioCodec is not null)
            {
                RadioCodec.QueueBroadcast("Command", consequence, "faction_status");
            }
        }
    }

    private void ConnectRealtimeSignals()
    {
        if (RadioCodec is not null)
        {
            RadioCodec.Connect(RadioCodecManager.SignalName.TransmissionStarted, Callable.From((string sender, string message) =>
            {
                RaiseGameEvent(new StringName("radio_transmission_started"), new Godot.Collections.Dictionary
                {
                    ["sender"] = sender,
                    ["message"] = message
                });
            }));

            RadioCodec.Connect(RadioCodecManager.SignalName.RouteChanged, Callable.From((string routeId, string reason) =>
            {
                RaiseGameEvent(new StringName("route_changed"), new Godot.Collections.Dictionary
                {
                    ["route_id"] = routeId,
                    ["reason"] = reason
                });
            }));
        }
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
