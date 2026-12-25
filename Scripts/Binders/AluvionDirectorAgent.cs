using System;
using Convergence.Core;
using Godot;
using Sinerys.Vision.Modes.Horde;

namespace Convergence.Binders;

public enum AluvionBranch : byte
{
    None,
    C,
    D,
    F
}

public enum AluvionRule : byte
{
    None,
    LowFpsWaveThrottle,
    HighTensionEscalation,
    ClaustrophobiaEscalation,
    VisualBiasDominance,
    BiasMarginTieBreak
}

public readonly record struct AluvionBiasSnapshot(
    long BranchCA,
    long BranchCB,
    long BranchDA,
    long BranchDB,
    long BranchFA,
    long BranchFB);

public readonly record struct AluvionDecision(
    bool IsLowFpsWaveThrottleRequired,
    bool IsHighTensionEscalationRequired,
    bool IsClaustrophobiaEscalationRequired,
    bool IsBiasThresholdMet,
    bool IsBiasTieBreakRequired,
    AluvionBranch SelectedBranch,
    AluvionRule AppliedRule,
    AluvionBranch BiasWinner,
    float TargetSpawnMultiplier,
    int DirectorEnemyLimit,
    double BiasShare,
    double BiasMargin);

public static class AluvionRules
{
    public const int LowFpsThreshold = 45;
    public const double BiasThreshold = 0.60;
    public const float TensionThreshold = 0.7f;
    public const float ClaustrophobiaThreshold = 0.8f;
    public const int MinimumConcurrentEnemies = 120;
    public const float LowFpsSpawnMultiplier = 0.8f;
    public const float FeintSpawnMultiplier = 0.9f;
    public const float BiasEscalationSpawnMultiplier = 1.25f;

    public static AluvionDecision Evaluate(
        int fps,
        float tension,
        float claustrophobia,
        in AluvionBiasSnapshot bias)
    {
        if (fps < 0)
            throw new ArgumentOutOfRangeException(nameof(fps));
        if (!float.IsFinite(tension) || tension is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(tension));
        if (!float.IsFinite(claustrophobia) || claustrophobia is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(claustrophobia));
        ValidateBias(bias);

        bool lowFps = fps > 0 && fps < LowFpsThreshold;
        bool highTension = tension >= TensionThreshold;
        bool highClaustrophobia = claustrophobia > ClaustrophobiaThreshold;

        BiasScore cBias = GetBias(bias.BranchCA, bias.BranchCB, AluvionBranch.C);
        BiasScore dBias = GetBias(bias.BranchDA, bias.BranchDB, AluvionBranch.D);
        BiasScore fBias = GetBias(bias.BranchFA, bias.BranchFB, AluvionBranch.F);
        BiasScore biasWinner = default;
        SelectGreaterMargin(cBias, ref biasWinner);
        SelectGreaterMargin(dBias, ref biasWinner);
        SelectGreaterMargin(fBias, ref biasWinner);

        bool biasDominant = biasWinner.IsQualified;
        int qualifiedBiasCount =
            (cBias.IsQualified ? 1 : 0) +
            (dBias.IsQualified ? 1 : 0) +
            (fBias.IsQualified ? 1 : 0);

        AluvionBranch selectedBranch;
        AluvionRule rule;
        bool tieBreakRequired = false;
        if (lowFps)
        {
            selectedBranch = AluvionBranch.C;
            rule = AluvionRule.LowFpsWaveThrottle;
        }
        else if (highTension)
        {
            selectedBranch = AluvionBranch.D;
            rule = AluvionRule.HighTensionEscalation;
        }
        else if (highClaustrophobia)
        {
            selectedBranch = AluvionBranch.C;
            rule = AluvionRule.ClaustrophobiaEscalation;
        }
        else if (biasDominant)
        {
            selectedBranch = biasWinner.Branch;
            tieBreakRequired = qualifiedBiasCount > 1;
            rule = tieBreakRequired
                ? AluvionRule.BiasMarginTieBreak
                : AluvionRule.VisualBiasDominance;
        }
        else
        {
            selectedBranch = AluvionBranch.None;
            rule = AluvionRule.None;
        }

        float targetSpawnMultiplier = GetTargetSpawnMultiplier(
            lowFps,
            highTension,
            highClaustrophobia,
            claustrophobia,
            selectedBranch);
        int directorEnemyLimit = GetDirectorEnemyLimit(
            tension,
            claustrophobia,
            selectedBranch,
            lowFps,
            highTension,
            highClaustrophobia);

        return new AluvionDecision(
            lowFps,
            highTension,
            highClaustrophobia,
            biasDominant,
            tieBreakRequired,
            selectedBranch,
            rule,
            biasDominant ? biasWinner.Branch : AluvionBranch.None,
            targetSpawnMultiplier,
            directorEnemyLimit,
            biasDominant ? biasWinner.Share : 0.0,
            biasDominant ? biasWinner.Margin : double.NegativeInfinity);
    }

    private static float GetTargetSpawnMultiplier(
        bool lowFps,
        bool highTension,
        bool highClaustrophobia,
        float claustrophobia,
        AluvionBranch selectedBranch)
    {
        if (lowFps)
            return LowFpsSpawnMultiplier;

        float target = highTension
            ? HordeModeController.MaximumDynamicSpawnMultiplier
            : 1.0f;
        if (highClaustrophobia)
        {
            float claustrophobiaTarget = Mathf.Lerp(
                1.0f,
                HordeModeController.MaximumDynamicSpawnMultiplier,
                Mathf.InverseLerp(ClaustrophobiaThreshold, 1.0f, claustrophobia));
            target = Mathf.Max(target, claustrophobiaTarget);
        }

        if (!highTension && !highClaustrophobia)
        {
            target = selectedBranch switch
            {
                AluvionBranch.C => 1.0f,
                AluvionBranch.D => BiasEscalationSpawnMultiplier,
                AluvionBranch.F => FeintSpawnMultiplier,
                _ => target
            };
        }

        return Mathf.Clamp(
            target,
            HordeModeController.MinimumDynamicSpawnMultiplier,
            HordeModeController.MaximumDynamicSpawnMultiplier);
    }

    private static int GetDirectorEnemyLimit(
        float tension,
        float claustrophobia,
        AluvionBranch selectedBranch,
        bool lowFps,
        bool highTension,
        bool highClaustrophobia)
    {
        float pressure = Mathf.Max(tension, claustrophobia);
        int limit = Mathf.RoundToInt(Mathf.Lerp(
            MinimumConcurrentEnemies,
            HordeModeController.MaximumConcurrentEnemies,
            pressure));

        if (lowFps || selectedBranch == AluvionBranch.C &&
            !highTension && !highClaustrophobia)
            return MinimumConcurrentEnemies;

        if (selectedBranch == AluvionBranch.F)
        {
            return Mathf.RoundToInt(Mathf.Lerp(
                MinimumConcurrentEnemies,
                limit,
                FeintSpawnMultiplier));
        }

        return limit;
    }

    private static BiasScore GetBias(long a, long b, AluvionBranch branch)
    {
        double total = (double)a + b;
        if (total == 0.0)
            return default;

        double share = a / total;
        double margin = share - BiasThreshold;
        return new BiasScore(branch, share, margin, margin >= 0.0);
    }

    private static void SelectGreaterMargin(BiasScore candidate, ref BiasScore winner)
    {
        if (candidate.IsQualified &&
            (!winner.IsQualified || candidate.Margin > winner.Margin))
        {
            winner = candidate;
        }
    }

    private static void ValidateBias(in AluvionBiasSnapshot bias)
    {
        if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
            bias.BranchDA < 0 || bias.BranchDB < 0 ||
            bias.BranchFA < 0 || bias.BranchFB < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bias));
        }
    }

    private readonly record struct BiasScore(
        AluvionBranch Branch,
        double Share,
        double Margin,
        bool IsQualified);
}

public partial class AluvionDirectorAgent : Node, ISynapseAgent
{
    private const float UpdateInterval = 0.25f;

    private HordeModeController? _hordeController;
    private float _currentSpawnMultiplier = 1.0f;
    private float _updateTimer;
    private long _branchCA;
    private long _branchCB;
    private long _branchDA;
    private long _branchDB;
    private long _branchFA;
    private long _branchFB;

    public string AgentName => "Aluvion_Director";
    public AgentBias Bias => AgentBias.Gameplay;
    public bool IsActive { get; set; } = true;
    public HordeModeController? BoundHordeController => _hordeController;
    public AluvionDecision CurrentDecision { get; private set; }
    public bool IsLowFpsWaveThrottleRequired =>
        CurrentDecision.IsLowFpsWaveThrottleRequired;
    public bool IsHighTensionEscalationRequired =>
        CurrentDecision.IsHighTensionEscalationRequired;
    public bool IsClaustrophobiaEscalationRequired =>
        CurrentDecision.IsClaustrophobiaEscalationRequired;
    public bool IsBiasThresholdMet => CurrentDecision.IsBiasThresholdMet;
    public bool IsBiasTieBreakRequired => CurrentDecision.IsBiasTieBreakRequired;

    public override void _Ready()
    {
        AIOrchestrator orchestrator = AIOrchestrator.Instance
            ?? throw new InvalidOperationException("AIOrchestrator must be registered as an Autoload.");
        orchestrator.RegisterAgent(this);
    }

    public override void _ExitTree()
    {
        if (AIOrchestrator.Instance is { } orchestrator)
            orchestrator.UnregisterAgent(this);
        else
            ShutdownSynapse();
    }

    public void InitializeSynapse()
    {
        if (_hordeController is null)
            _hordeController = FindHordeControllerAncestor();

        GD.Print($"[{AgentName}] Inicializado.");
    }

    public void BindHordeController(HordeModeController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        if (!GodotObject.IsInstanceValid(controller))
            throw new ObjectDisposedException(nameof(controller));
        if (_hordeController is not null &&
            GodotObject.IsInstanceValid(_hordeController) &&
            !ReferenceEquals(_hordeController, controller))
        {
            throw new InvalidOperationException(
                "AluvionDirectorAgent is already bound to another HordeModeController.");
        }

        _hordeController = controller;
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        if (!double.IsFinite(delta) || delta < 0.0)
            throw new ArgumentOutOfRangeException(nameof(delta));
        if (_hordeController is null ||
            !GodotObject.IsInstanceValid(_hordeController))
        {
            return;
        }

        _updateTimer += (float)delta;
        if (_updateTimer < UpdateInterval)
            return;

        _updateTimer %= UpdateInterval;
        float tension = SanitizeTelemetry(telemetry.CurrentTensionLevel);
        float claustrophobia = SanitizeTelemetry(telemetry.ClaustrophobiaLevel);
        double measuredFps = Engine.GetFramesPerSecond();
        int fps = double.IsFinite(measuredFps) && measuredFps > 0.0
            ? (int)Math.Min(measuredFps, int.MaxValue)
            : 0;
        CurrentDecision = AluvionRules.Evaluate(
            fps,
            tension,
            claustrophobia,
            new AluvionBiasSnapshot(
                _branchCA,
                _branchCB,
                _branchDA,
                _branchDB,
                _branchFA,
                _branchFB));

        RecordBiasSample(
            AluvionBranch.C,
            CurrentDecision.IsLowFpsWaveThrottleRequired ||
                CurrentDecision.IsClaustrophobiaEscalationRequired);
        RecordBiasSample(
            AluvionBranch.D,
            CurrentDecision.IsHighTensionEscalationRequired);
        RecordBiasSample(
            AluvionBranch.F,
            !CurrentDecision.IsLowFpsWaveThrottleRequired &&
                !CurrentDecision.IsHighTensionEscalationRequired &&
                !CurrentDecision.IsClaustrophobiaEscalationRequired);

        float smoothing = Mathf.Clamp((float)delta * 0.5f, 0.0f, 1.0f);
        _currentSpawnMultiplier = Mathf.Lerp(
            _currentSpawnMultiplier,
            CurrentDecision.TargetSpawnMultiplier,
            smoothing);
        _hordeController.SetDynamicSpawnMultiplier(_currentSpawnMultiplier);
        _hordeController.SetClaustrophobiaLevel(claustrophobia);
        _hordeController.SetDynamicMaximumConcurrentEnemies(
            CurrentDecision.DirectorEnemyLimit);
    }

    public void RecordBiasSample(AluvionBranch branch, bool favorsA)
    {
        switch (branch)
        {
            case AluvionBranch.C:
                IncrementBias(ref _branchCA, ref _branchCB, favorsA);
                break;
            case AluvionBranch.D:
                IncrementBias(ref _branchDA, ref _branchDB, favorsA);
                break;
            case AluvionBranch.F:
                IncrementBias(ref _branchFA, ref _branchFB, favorsA);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(branch));
        }
    }

    public void ShutdownSynapse()
    {
        if (_hordeController is not null &&
            GodotObject.IsInstanceValid(_hordeController))
        {
            _hordeController.SetDynamicSpawnMultiplier(1.0f);
            _hordeController.SetClaustrophobiaLevel(0.0f);
            _hordeController.SetDynamicMaximumConcurrentEnemies(
                HordeModeController.MaximumConcurrentEnemies);
        }

        _hordeController = null;
        _currentSpawnMultiplier = 1.0f;
        _updateTimer = 0.0f;
        CurrentDecision = default;
    }

    private HordeModeController? FindHordeControllerAncestor()
    {
        Node? ancestor = GetParent();
        while (ancestor is not null)
        {
            if (ancestor is HordeModeController controller)
                return controller;
            ancestor = ancestor.GetParent();
        }

        return null;
    }

    private static float SanitizeTelemetry(float value) =>
        float.IsFinite(value) ? Mathf.Clamp(value, 0.0f, 1.0f) : 0.0f;

    private static void IncrementBias(ref long a, ref long b, bool favorsA)
    {
        ref long counter = ref (favorsA ? ref a : ref b);
        if (counter < long.MaxValue)
            counter++;
    }
}
