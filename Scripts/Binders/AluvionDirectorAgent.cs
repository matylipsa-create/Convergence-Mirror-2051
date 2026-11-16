using System;
using Convergence.Core;
using Godot;
using Sinerys.Vision.Modes.Horde;

namespace Convergence.Binders;

public partial class AluvionDirectorAgent : Node, ISynapseAgent
{
    private const float UpdateInterval = 0.25f;
    private const float TensionThreshold = 0.7f;
    private const float FpsGuardThreshold = 60.0f;
    private const float FpsGuardSpawnMultiplier = 0.8f;
    private const float MinimumConcurrentEnemies = 120.0f;
    private HordeModeController? _hordeController;
    private float _currentSpawnMultiplier = 1.0f;
    private float _fpsGuardMultiplier = 1.0f;
    private float _updateTimer;

    public string AgentName => "Aluvion_Director";
    public AgentBias Bias => AgentBias.Gameplay;
    public bool IsActive { get; set; } = true;

    public override void _Ready()
    {
        AIOrchestrator orchestrator = AIOrchestrator.Instance
            ?? throw new InvalidOperationException("AIOrchestrator must be registered as an Autoload.");
        orchestrator.RegisterAgent(this);
    }

    public override void _ExitTree()
    {
        AIOrchestrator.Instance?.UnregisterAgent(this);
        ShutdownSynapse();
    }

    public void InitializeSynapse()
    {
        _hordeController = GetParent() as HordeModeController
            ?? throw new InvalidOperationException(
                "AluvionDirectorAgent must be a child of HordeModeController.");
        GD.Print($"[{AgentName}] Inicializado.");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        if (_hordeController is null || !GodotObject.IsInstanceValid(_hordeController))
        {
            return;
        }

        _updateTimer += (float)delta;
        if (_updateTimer < UpdateInterval)
        {
            return;
        }

        _updateTimer %= UpdateInterval;
        float claustrophobicPressure = Mathf.Clamp(telemetry.ClaustrophobiaLevel, 0.0f, 1.0f);
        float targetMultiplier = telemetry.CurrentTensionLevel >= TensionThreshold
            ? HordeModeController.MaximumDynamicSpawnMultiplier
            : 1.0f;
        if (claustrophobicPressure > 0.8f)
        {
            targetMultiplier = Mathf.Max(
                targetMultiplier,
                Mathf.Lerp(
                    1.0f,
                    HordeModeController.MaximumDynamicSpawnMultiplier,
                    Mathf.InverseLerp(0.8f, 1.0f, claustrophobicPressure)));
        }
        float smoothing = Mathf.Clamp((float)delta * 0.5f, 0.0f, 1.0f);
        _currentSpawnMultiplier = Mathf.Lerp(_currentSpawnMultiplier, targetMultiplier, smoothing);

        double framesPerSecond = Engine.GetFramesPerSecond();
        float fpsTarget = framesPerSecond > 0.0 && framesPerSecond < FpsGuardThreshold
            ? FpsGuardSpawnMultiplier
            : 1.0f;
        _fpsGuardMultiplier = Mathf.Lerp(_fpsGuardMultiplier, fpsTarget, smoothing);

        _hordeController.SetDynamicSpawnMultiplier(
            _currentSpawnMultiplier * _fpsGuardMultiplier);
        _hordeController.SetClaustrophobiaLevel(claustrophobicPressure);
        float tension = Mathf.Clamp(
            Mathf.Max(telemetry.CurrentTensionLevel, claustrophobicPressure),
            0.0f,
            1.0f);
        int enemyLimit = Mathf.RoundToInt(Mathf.Lerp(
            MinimumConcurrentEnemies,
            HordeModeController.MaximumConcurrentEnemies,
            tension));
        _hordeController.SetDynamicMaximumConcurrentEnemies(enemyLimit);
    }

    public void ShutdownSynapse()
    {
        _hordeController = null;
    }
}
