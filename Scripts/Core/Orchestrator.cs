using System;
using System.Collections.Generic;
using System.Text.Json;
using ConquerOfDarkness.Campaign;
using ConquerOfDarkness.Contracts;
using ConquerOfDarkness.Narrative;
using ConquerOfDarkness.Social;
using ConquerOfDarkness.World;
using Godot;
using Convergence.UI;
using Sinerys.Vision.Core.Payloads;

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

	[Signal]
	public delegate void MissionResultPublishedEventHandler(string payloadJson);

	[Signal]
	public delegate void PermanentBossRewardPublishedEventHandler(string payloadJson);

	[Signal]
	public delegate void PresentationStateWordChangedEventHandler(long stateWord);

	[Signal]
	public delegate void CombatDeathPublishedEventHandler(int actorId, int killerId, bool isLastHit, int waveIdx);

	[Signal]
	public delegate void BossKillAwardEventHandler(int actorId, int killerId, int waveIdx);

	private static readonly StringName CrisisTensionParameter = new("crisis_tension");
	private static readonly StringName ZoneChangedEvent = new("world.zone_changed");
	private static readonly StringName BossKillAwardEvent = new("boss_kill_award");
	private readonly List<ShaderMaterial> _tensionMaterials = new();
	private float _crisisTension;
	private int _points;
	private int _scrap;
	private SynerisDaemon? _daemon;
	private SynerisDirector? _director;
	private CampaignDirector? _campaign;
	private CombatPresentationRelay? _combatPresentationRelay;
	private bool _realtimeSignalsConnected;
	private uint _stateWord;
	public string LastMissionResultJson { get; private set; } = string.Empty;
	public string LastPermanentBossRewardJson { get; private set; } = string.Empty;

	public static Orchestrator? Instance { get; private set; }

	public RadioCodecManager? RadioCodec { get; private set; }
	public CampRecruitmentAndTrainingDirector? RecruitmentDirector { get; private set; }
	public RegionalMutatorRegistry? RegionalMutators { get; private set; }
	public FactionConsequencesResolver? FactionConsequences { get; private set; }
	public float CrisisTension => _crisisTension;
	public int Points => _points;
	public int Scrap => _scrap;
	public uint StateWord => _stateWord;
	public SynerisDirector? Director => _director;
	public CampaignDirector? Campaign => _campaign;

	public override void _Ready()
	{
		_daemon = GetNodeOrNull<SynerisDaemon>("SynerisDaemon");
		_director = GetNodeOrNull<SynerisDirector>("SynerisDirector");
		_campaign = GetNodeOrNull<CampaignDirector>("CampaignDirector");
		_combatPresentationRelay = GetNodeOrNull<CombatPresentationRelay>("CombatPresentationRelay");

		if (_daemon is null || _director is null || _campaign is null || _combatPresentationRelay is null)
		{
			throw new InvalidOperationException(
				"Orchestrator requires SynerisDaemon, SynerisDirector, CampaignDirector, and CombatPresentationRelay child nodes.");
		}

		BindCampaignSystems(_campaign);
		AddChild(new CodecController { Name = "CodecController" });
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

	public static uint PackStateWord(ushort characterId, byte systemId, byte playerMeta) =>
		((uint)characterId << 16) | ((uint)systemId << 8) | playerMeta;

	public void SetPresentationStateWord(ushort characterId, byte systemId, byte playerMeta)
	{
		_stateWord = PackStateWord(characterId, systemId, playerMeta);
	}

	public void SetPresentationFlag(byte flagMask, bool enabled)
	{
		_stateWord = BooleanAtlasMasks.WithFlag(_stateWord, flagMask, enabled);
	}

	public void SetPresentationHysteresis(
		byte flagMask,
		float value,
		float setThreshold,
		float resetThreshold)
	{
		_stateWord = BooleanAtlasMasks.WithHysteresis(
			_stateWord,
			flagMask,
			value,
			setThreshold,
			resetThreshold);
	}

	public void ClearEncounterLatches()
	{
		_stateWord = BooleanAtlasMasks.ClearEncounterLatches(_stateWord);
	}

	public void ResetPresentationWord()
	{
		_stateWord = BooleanAtlasMasks.ResetPresentationWord(_stateWord);
	}

	public bool EnqueueCombatDeath(
		int actorId,
		int killerId,
		bool isLastHit,
		int waveIdx,
		bool isBoss = false)
	{
		if (actorId is < 0 or > ushort.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(actorId));
		if (killerId is < 0 or > ushort.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(killerId));
		if (waveIdx is < 0 or > byte.MaxValue)
			throw new ArgumentOutOfRangeException(nameof(waveIdx));

		CombatPresentationRelay relay = _combatPresentationRelay
			?? throw new InvalidOperationException("Combat presentation relay is not initialized.");
		return relay.TryEnqueueDeath(
			(ushort)actorId,
			(ushort)killerId,
			isLastHit,
			(byte)waveIdx,
			isBoss);
	}

	public void PublishZoneChanged(int zoneId)
	{
		if (zoneId is < 0 or > 2)
			throw new ArgumentOutOfRangeException(nameof(zoneId));

		RaiseGameEvent(ZoneChangedEvent, Variant.From(zoneId));
	}

	internal void PublishPresentationStateWord(uint stateWord)
	{
		EmitSignal(SignalName.PresentationStateWordChanged, (long)stateWord);
	}

	internal void PublishCombatDeath(
		ushort actorId,
		ushort killerId,
		bool isLastHit,
		byte waveIdx)
	{
		EmitSignal(
			SignalName.CombatDeathPublished,
			(int)actorId,
			(int)killerId,
			isLastHit,
			(int)waveIdx);
	}

	internal void PublishBossKillAward(ushort actorId, ushort killerId, byte waveIdx)
	{
		EmitSignal(
			SignalName.BossKillAward,
			(int)actorId,
			(int)killerId,
			(int)waveIdx);

		Godot.Collections.Dictionary payload = new()
		{
			["actorId"] = (int)actorId,
			["killerId"] = (int)killerId,
			["waveIdx"] = (int)waveIdx
		};
		RaiseGameEvent(BossKillAwardEvent, payload);
	}

	public void PublishCombatPatternDecision(string decisionJson)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(decisionJson);
		using JsonDocument document = JsonDocument.Parse(decisionJson);
		if (document.RootElement.ValueKind != JsonValueKind.Object)
		{
			throw new ArgumentException("Combat pattern decisions must be JSON objects.", nameof(decisionJson));
		}

		RaiseGameEvent(new StringName("combat.pattern_decision"), decisionJson);
	}

	public void PublishMissionResultJson(string payloadJson)
	{
		MissionResultPayload result = GamePayloadJson.Deserialize<MissionResultPayload>(payloadJson);
		result.Validate();
		LastMissionResultJson = GamePayloadJson.Serialize(result);
		EmitSignal(SignalName.MissionResultPublished, LastMissionResultJson);
		RaiseGameEvent(new StringName("mission.result_recorded"), LastMissionResultJson);
	}

	public void PublishPermanentBossRewardJson(string payloadJson)
	{
		PermanentBossRewardPayload reward =
			GamePayloadJson.Deserialize<PermanentBossRewardPayload>(payloadJson);
		reward.Validate();
		LastPermanentBossRewardJson = GamePayloadJson.Serialize(reward);
		EmitSignal(SignalName.PermanentBossRewardPublished, LastPermanentBossRewardJson);
		RaiseGameEvent(new StringName("progression.permanent_boss_reward"), LastPermanentBossRewardJson);
	}

	public void BindCampaignSystems(CampaignDirector campaign)
	{
		_campaign = campaign;

		if (RadioCodec is null)
		{
			RadioCodec = GetNodeOrNull<RadioCodecManager>("RadioCodecManager") ?? new RadioCodecManager();
			if (!HasNode("RadioCodecManager"))
			{
				RadioCodec.Name = "RadioCodecManager";
				CallDeferred(Node.MethodName.AddChild, RadioCodec);
			}
		}

		if (RecruitmentDirector is null)
		{
			RecruitmentDirector = GetNodeOrNull<CampRecruitmentAndTrainingDirector>("CampRecruitmentAndTrainingDirector") ?? new CampRecruitmentAndTrainingDirector();
			if (!HasNode("CampRecruitmentAndTrainingDirector"))
			{
				RecruitmentDirector.Name = "CampRecruitmentAndTrainingDirector";
				CallDeferred(Node.MethodName.AddChild, RecruitmentDirector);
			}
		}

		if (RegionalMutators is null)
		{
			RegionalMutators = GetNodeOrNull<RegionalMutatorRegistry>("RegionalMutatorRegistry") ?? new RegionalMutatorRegistry();
			if (!HasNode("RegionalMutatorRegistry"))
			{
				RegionalMutators.Name = "RegionalMutatorRegistry";
				CallDeferred(Node.MethodName.AddChild, RegionalMutators);
			}
		}

		if (FactionConsequences is null)
		{
			FactionConsequences = GetNodeOrNull<FactionConsequencesResolver>("FactionConsequencesResolver") ?? new FactionConsequencesResolver();
			if (!HasNode("FactionConsequencesResolver"))
			{
				FactionConsequences.Name = "FactionConsequencesResolver";
				CallDeferred(Node.MethodName.AddChild, FactionConsequences);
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
		if (RadioCodec is null || _realtimeSignalsConnected)
		{
			return;
		}

		RadioCodec.TransmissionStarted += OnTransmissionStarted;
		RadioCodec.RouteChanged += OnRouteChanged;
		_realtimeSignalsConnected = true;
	}

	private void OnTransmissionStarted(string sender, string message)
	{
		RaiseGameEvent(new StringName("radio_transmission_started"), new Godot.Collections.Dictionary
		{
			["sender"] = sender,
			["message"] = message
		});
	}

	private void OnRouteChanged(string routeId, string reason)
	{
		RaiseGameEvent(new StringName("route_changed"), new Godot.Collections.Dictionary
		{
			["route_id"] = routeId,
			["reason"] = reason
		});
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
