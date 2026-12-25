using System;
using System.Collections.Generic;
using ConquerOfDarkness;
using Convergence.Binders;
using Convergence.Progression;
using Godot;

namespace Convergence.Core;

public partial class AIOrchestrator : Node
{
    private readonly List<ISynapseAgent> _agents = new();

    public static AIOrchestrator? Instance { get; private set; }
    public GlobalTelemetry Telemetry { get; } = new();
    public GameStateMachine? StateMachine { get; private set; }
    public CombatPatternBinder? CombatPatterns { get; private set; }
    public ArtbinderSynapseAgent? Artbinder { get; private set; }
    public JsonSynapseAgent? JsonPersistence { get; private set; }
    public RestProtocolAgent? RestProtocol { get; private set; }
    public PathSystem? PathProgression { get; private set; }
    public MusicSfXBinderAgent? MusicBinder { get; private set; }
    public HorrorDirector? ImmersionDirector { get; private set; }

    public override void _EnterTree()
    {
        if (Instance is not null && Instance != this)
        {
            throw new InvalidOperationException("Only one AIOrchestrator may exist.");
        }

        Instance = this;
    }

    public override void _Ready()
    {
        PathProgression = new PathSystem { Name = "PathSystem" };
        AddChild(PathProgression);
        RegisterAgent(PathProgression);

        var enemyCatalogLoader = new EnemyCatalogLoader { Name = "EnemyCatalogLoader" };
        AddChild(enemyCatalogLoader);
        RegisterAgent(enemyCatalogLoader);

        CombatPatterns = new CombatPatternBinder { Name = "CombatPatternBinder" };
        AddChild(CombatPatterns);
        RegisterAgent(CombatPatterns);

        var jsonAgent = new JsonSynapseAgent { Name = "JsonSynapseAgent" };
        JsonPersistence = jsonAgent;
        AddChild(jsonAgent);
        RegisterAgent(jsonAgent);

        var artbinder = new ArtbinderSynapseAgent { Name = "ArtbinderSynapseAgent" };
        Artbinder = artbinder;
        AddChild(artbinder);
        RegisterAgent(artbinder);
        HardwareCapabilityDetector? hardware = GetTree().Root.GetNodeOrNull<HardwareCapabilityDetector>(
            "/root/HardwareCapabilityDetector");
        if (hardware is not null)
        {
            artbinder.SetLowFpsThreshold(
                HardwareCapabilityDetector.GetLowFpsThresholdForProfile(
                    hardware.RecommendedProfile));
            artbinder.SetHardwareProfile(hardware.RecommendedProfile);
        }

        var voiceBinder = new VoiceBinderAgent { Name = "VoiceBinderAgent" };
        AddChild(voiceBinder);
        RegisterAgent(voiceBinder);

        var restAgent = new RestProtocolAgent { Name = "RestProtocolAgent" };
        RestProtocol = restAgent;
        AddChild(restAgent);
        RegisterAgent(restAgent);

        var musicAgent = new MusicSfXBinderAgent { Name = "MusicSfXBinderAgent" };
        MusicBinder = musicAgent;
        AddChild(musicAgent);
        RegisterAgent(musicAgent);

        var reactiveAudio = new Convergence.Audio.ReactiveAudioDirector
        {
            Name = "ReactiveAudioDirector"
        };
        AddChild(reactiveAudio);
        RegisterAgent(reactiveAudio);

        var proceduralAudio = new Convergence.Audio.ProceduralAudioDirector
        {
            Name = "ProceduralAudioDirector"
        };
        AddChild(proceduralAudio);
        RegisterAgent(proceduralAudio);

        var horrorDirector = new HorrorDirector { Name = "HorrorDirector" };
        ImmersionDirector = horrorDirector;
        horrorDirector.Configure(musicAgent, artbinder, voiceBinder);
        AddChild(horrorDirector);

        StateMachine = new GameStateMachine { Name = "GameStateMachine" };
        StateMachine.Configure(horrorDirector);
        AddChild(StateMachine);

        GD.Print("[AIOrchestrator] Bus central inicializado.");
    }

    public void RegisterAgent(ISynapseAgent agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        if (agent is Node node &&
            (!GodotObject.IsInstanceValid(node) || !node.IsInsideTree()))
        {
            throw new ArgumentException(
                "A Synapse agent node must be valid and inside the scene tree.",
                nameof(agent));
        }
        if (_agents.Contains(agent))
        {
            return;
        }

        agent.InitializeSynapse();
        _agents.Add(agent);
        GD.Print($"[AIOrchestrator] Agente registrado: {agent.AgentName}");
    }

    public void UnregisterAgent(ISynapseAgent agent)
    {
        ArgumentNullException.ThrowIfNull(agent);
        if (agent is Node node && !GodotObject.IsInstanceValid(node))
        {
            _agents.Remove(agent);
            return;
        }
        if (_agents.Remove(agent))
        {
            agent.ShutdownSynapse();
        }
    }

    public override void _Process(double delta)
    {
        Telemetry.CurrentTensionLevel = Mathf.Clamp(
            Orchestrator.Instance?.CrisisTension ?? 0.0f,
            0.0f,
            1.0f);
        Telemetry.ClaustrophobiaLevel = Mathf.Clamp(
            Telemetry.CurrentTensionLevel * 0.65f +
            (Telemetry.ActiveEnemies > 40 ? 0.35f : 0.0f),
            0.0f,
            1.0f);

        foreach (ISynapseAgent agent in _agents)
        {
            if (agent.IsActive)
            {
                agent.SynapseProcess(delta, Telemetry);
            }
        }
    }

    public override void _ExitTree()
    {
        for (int index = _agents.Count - 1; index >= 0; index--)
        {
            ISynapseAgent agent = _agents[index];
            _agents.RemoveAt(index);
            agent.ShutdownSynapse();
        }

        StateMachine = null;
        CombatPatterns = null;
        Artbinder = null;
        JsonPersistence = null;
        RestProtocol = null;
        PathProgression = null;
        MusicBinder = null;
        ImmersionDirector = null;
        if (Instance == this)
        {
            Instance = null;
        }
    }
}
