using System;
using ConquerOfDarkness;
using Godot;
using Convergence.Core;

namespace Convergence.Binders;

public enum MusicSfxBranch : byte
{
    None,
    C,
    D,
    F
}

public enum MusicSfxRule : byte
{
    None,
    MusicManagerUnavailable,
    HorrorPressureResponse,
    TensionCrescendo,
    BiasDominanceTieBreak,
    CalmBaseline
}

public readonly record struct MusicSfxBiasSnapshot(
    long BranchCA,
    long BranchCB,
    long BranchDA,
    long BranchDB,
    long BranchFA,
    long BranchFB);

public readonly record struct MusicSfxDecision(
    bool IsTensionElevated,
    bool IsHorrorPressureHigh,
    bool IsClaustrophobiaHigh,
    bool IsMusicManagerAvailable,
    bool IsBiasThresholdMet,
    MusicSfxBranch SelectedBranch,
    MusicSfxRule AppliedRule,
    MusicSfxBranch BiasWinner,
    double BiasShare,
    double BiasMargin,
    float TargetHorrorIntensity);

public static class MusicSfxRules
{
    public const double BiasThreshold = 0.60;
    public const float TensionThreshold = 0.60f;
    public const float HorrorIntensityThreshold = 0.60f;
    public const float ClaustrophobiaThreshold = 0.50f;

    public static MusicSfxDecision Evaluate(
        float tension,
        HorrorLevel horror,
        float horrorIntensity,
        float claustrophobia,
        bool isMusicManagerAvailable,
        in MusicSfxBiasSnapshot bias)
    {
        ValidateUnitRange(tension, nameof(tension));
        ValidateUnitRange(horrorIntensity, nameof(horrorIntensity));
        ValidateUnitRange(claustrophobia, nameof(claustrophobia));
        if (!Enum.IsDefined(typeof(HorrorLevel), horror))
            throw new ArgumentOutOfRangeException(nameof(horror));
        ValidateBias(bias);

        bool tensionElevated = tension >= TensionThreshold;
        bool horrorPressureHigh =
            horror is HorrorLevel.Dread or HorrorLevel.Terror ||
            horrorIntensity >= HorrorIntensityThreshold;
        bool claustrophobiaHigh = claustrophobia > ClaustrophobiaThreshold;

        BiasScore winner = default;
        SelectGreaterMargin(
            GetBias(bias.BranchCA, bias.BranchCB, MusicSfxBranch.C),
            ref winner);
        SelectGreaterMargin(
            GetBias(bias.BranchDA, bias.BranchDB, MusicSfxBranch.D),
            ref winner);
        SelectGreaterMargin(
            GetBias(bias.BranchFA, bias.BranchFB, MusicSfxBranch.F),
            ref winner);

        MusicSfxBranch branch;
        MusicSfxRule rule;
        if (!isMusicManagerAvailable)
        {
            branch = MusicSfxBranch.C;
            rule = MusicSfxRule.MusicManagerUnavailable;
        }
        else if (horrorPressureHigh || claustrophobiaHigh)
        {
            branch = MusicSfxBranch.F;
            rule = MusicSfxRule.HorrorPressureResponse;
        }
        else if (tensionElevated)
        {
            branch = MusicSfxBranch.D;
            rule = MusicSfxRule.TensionCrescendo;
        }
        else if (winner.IsQualified)
        {
            branch = winner.Branch;
            rule = MusicSfxRule.BiasDominanceTieBreak;
        }
        else
        {
            branch = MusicSfxBranch.C;
            rule = MusicSfxRule.CalmBaseline;
        }

        float targetHorrorIntensity = horrorIntensity;
        if (claustrophobia > ClaustrophobiaThreshold)
        {
            targetHorrorIntensity = Mathf.Max(
                targetHorrorIntensity,
                Mathf.Lerp(0.55f, 1.0f, claustrophobia));
        }
        if (branch == MusicSfxBranch.D)
            targetHorrorIntensity = Mathf.Max(targetHorrorIntensity, tension * 0.5f);

        bool biasThresholdMet = winner.IsQualified;
        return new MusicSfxDecision(
            tensionElevated,
            horrorPressureHigh,
            claustrophobiaHigh,
            isMusicManagerAvailable,
            biasThresholdMet,
            branch,
            rule,
            biasThresholdMet ? winner.Branch : MusicSfxBranch.None,
            biasThresholdMet ? winner.Share : 0.0,
            biasThresholdMet ? winner.Margin : double.NegativeInfinity,
            Mathf.Clamp(targetHorrorIntensity, 0.0f, 1.0f));
    }

    private static void ValidateUnitRange(float value, string parameterName)
    {
        if (!float.IsFinite(value) || value is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(parameterName);
    }

    private static void ValidateBias(in MusicSfxBiasSnapshot bias)
    {
        if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
            bias.BranchDA < 0 || bias.BranchDB < 0 ||
            bias.BranchFA < 0 || bias.BranchFB < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bias));
        }
    }

    private static BiasScore GetBias(long a, long b, MusicSfxBranch branch)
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

    private readonly record struct BiasScore(
        MusicSfxBranch Branch,
        double Share,
        double Margin,
        bool IsQualified);
}

public partial class MusicSfXBinderAgent : Node, ISynapseAgent
{
    private const float MusicManagerLookupInterval = 1.0f;
    private const float BiasSampleInterval = 0.25f;

    private readonly long[] _biasA = new long[3];
    private readonly long[] _biasB = new long[3];
    private MusicManager? _musicManager;
    private float _musicManagerLookupRemaining;
    private float _biasSampleRemaining;
    private float _claustrophobiaLevel;

    public string AgentName => "Music_SFX_Synapse";
    public AgentBias Bias => AgentBias.Immersion;
    public bool IsActive { get; set; } = true;
    public float CurrentTension { get; private set; }
    public HorrorLevel CurrentHorror { get; private set; } = HorrorLevel.Calm;
    public float HorrorIntensity { get; private set; }
    public float AppliedHorrorIntensity { get; private set; }
    public MusicSfxDecision CurrentDecision { get; private set; }
    public int MusicManagerResolutionAttempts { get; private set; }
    public MusicManager? BoundMusicManager =>
        _musicManager is not null && GodotObject.IsInstanceValid(_musicManager)
            ? _musicManager
            : null;

    public void InitializeSynapse()
    {
        CurrentTension = 0.0f;
        CurrentHorror = HorrorLevel.Calm;
        HorrorIntensity = 0.0f;
        AppliedHorrorIntensity = 0.0f;
        _claustrophobiaLevel = 0.0f;
        _biasSampleRemaining = 0.0f;
        _musicManagerLookupRemaining = 0.0f;
        MusicManagerResolutionAttempts = 0;
        Array.Clear(_biasA);
        Array.Clear(_biasB);

        if (!TryResolveMusicManager())
            _musicManagerLookupRemaining = MusicManagerLookupInterval;
        EvaluateAndApply();
        GD.Print($"[{AgentName}] Música adaptativa lista.");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        if (!double.IsFinite(delta) || delta < 0.0)
            throw new ArgumentOutOfRangeException(nameof(delta));

        float elapsed = delta > float.MaxValue ? float.MaxValue : (float)delta;
        CurrentTension = SanitizeTelemetry(telemetry.CurrentTensionLevel);
        _claustrophobiaLevel = SanitizeTelemetry(telemetry.ClaustrophobiaLevel);
        HorrorIntensity = SanitizeTelemetry(telemetry.HorrorIntensity);
        if (_claustrophobiaLevel > MusicSfxRules.ClaustrophobiaThreshold)
        {
            HorrorIntensity = Mathf.Max(
                HorrorIntensity,
                Mathf.Lerp(0.55f, 1.0f, _claustrophobiaLevel));
        }

        UpdateMusicManagerBinding(elapsed);
        EvaluateAndApply();

        if (BoundMusicManager is null)
            return;

        _biasSampleRemaining += elapsed;
        if (_biasSampleRemaining < BiasSampleInterval)
            return;

        _biasSampleRemaining %= BiasSampleInterval;
        RecordContextBiasSample();
        EvaluateAndApply();
    }

    public void OnHorrorLevelChanged(HorrorLevel level, float intensity)
    {
        if (!Enum.IsDefined(typeof(HorrorLevel), level))
            throw new ArgumentOutOfRangeException(nameof(level));
        ValidateHorrorIntensity(intensity);

        CurrentHorror = level;
        HorrorIntensity = intensity;
        if (_claustrophobiaLevel > MusicSfxRules.ClaustrophobiaThreshold)
        {
            HorrorIntensity = Mathf.Max(
                HorrorIntensity,
                Mathf.Lerp(0.55f, 1.0f, _claustrophobiaLevel));
        }

        EvaluateAndApply();
        GD.Print($"[{AgentName}] Horror mix target: {level} ({intensity:0.00}).");
    }

    public void RecordBiasSample(MusicSfxBranch branch, bool favorsA)
    {
        int index = GetBranchIndex(branch);
        long[] counts = favorsA ? _biasA : _biasB;
        if (counts[index] < long.MaxValue)
            counts[index]++;
        EvaluateAndApply();
    }

    public void ShutdownSynapse()
    {
        MusicManager? manager = BoundMusicManager;
        manager?.SetHorrorIntensity(0.0f);
        _musicManager = null;
        CurrentTension = 0.0f;
        CurrentHorror = HorrorLevel.Calm;
        HorrorIntensity = 0.0f;
        AppliedHorrorIntensity = 0.0f;
        _claustrophobiaLevel = 0.0f;
        _musicManagerLookupRemaining = 0.0f;
        _biasSampleRemaining = 0.0f;
        MusicManagerResolutionAttempts = 0;
        Array.Clear(_biasA);
        Array.Clear(_biasB);
        CurrentDecision = default;
    }

    private void UpdateMusicManagerBinding(float delta)
    {
        if (BoundMusicManager is not null)
            return;

        _musicManager = null;
        _musicManagerLookupRemaining = Mathf.Max(0.0f, _musicManagerLookupRemaining - delta);
        if (_musicManagerLookupRemaining > 0.0f)
            return;

        if (!TryResolveMusicManager())
            _musicManagerLookupRemaining = MusicManagerLookupInterval;
    }

    private bool TryResolveMusicManager()
    {
        if (!IsInsideTree())
            return false;

        if (MusicManagerResolutionAttempts < int.MaxValue)
            MusicManagerResolutionAttempts++;

        MusicManager? manager = GetNodeOrNull<MusicManager>("/root/Orchestrator/MusicManager");
        if (manager is null || !GodotObject.IsInstanceValid(manager))
            manager = GetTree().GetFirstNodeInGroup("MusicManagers") as MusicManager;
        if (manager is null || !GodotObject.IsInstanceValid(manager))
            return false;

        _musicManager = manager;
        _musicManagerLookupRemaining = MusicManagerLookupInterval;
        return true;
    }

    private void EvaluateAndApply()
    {
        MusicSfxBiasSnapshot bias = new(
            _biasA[0],
            _biasB[0],
            _biasA[1],
            _biasB[1],
            _biasA[2],
            _biasB[2]);
        CurrentDecision = MusicSfxRules.Evaluate(
            CurrentTension,
            CurrentHorror,
            HorrorIntensity,
            _claustrophobiaLevel,
            BoundMusicManager is not null,
            in bias);
        AppliedHorrorIntensity = CurrentDecision.TargetHorrorIntensity;
        BoundMusicManager?.SetHorrorIntensity(AppliedHorrorIntensity);
    }

    private void RecordContextBiasSample()
    {
        bool pressureHigh =
            CurrentDecision.IsHorrorPressureHigh ||
            CurrentDecision.IsClaustrophobiaHigh;
        RecordBiasSampleWithoutEvaluation(
            MusicSfxBranch.C,
            !CurrentDecision.IsTensionElevated && !pressureHigh);
        RecordBiasSampleWithoutEvaluation(
            MusicSfxBranch.D,
            CurrentDecision.IsTensionElevated && !pressureHigh);
        RecordBiasSampleWithoutEvaluation(MusicSfxBranch.F, pressureHigh);
    }

    private void RecordBiasSampleWithoutEvaluation(MusicSfxBranch branch, bool favorsA)
    {
        int index = GetBranchIndex(branch);
        long[] counts = favorsA ? _biasA : _biasB;
        if (counts[index] < long.MaxValue)
            counts[index]++;
    }

    private static int GetBranchIndex(MusicSfxBranch branch)
    {
        return branch switch
        {
            MusicSfxBranch.C => 0,
            MusicSfxBranch.D => 1,
            MusicSfxBranch.F => 2,
            _ => throw new ArgumentOutOfRangeException(nameof(branch))
        };
    }

    private static float SanitizeTelemetry(float value) =>
        float.IsFinite(value) ? Mathf.Clamp(value, 0.0f, 1.0f) : 0.0f;

    private static void ValidateHorrorIntensity(float intensity)
    {
        if (!float.IsFinite(intensity) || intensity is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(intensity));
    }
}
