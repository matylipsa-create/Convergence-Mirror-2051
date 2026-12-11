using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using ConquerOfDarkness;
using ConquerOfDarkness.Core;
using Convergence.Core;
using Godot;
using Sinerys.Vision.Core;

namespace Convergence.Binders;

public enum CombatPatternBranch : byte
{
    None,
    C,
    D,
    F
}

public enum CombatPatternRule : byte
{
    None,
    PerfectParryStreak300,
    HeadOrPartFocusBias,
    MultiplayerAoe,
    PatternRead,
    BiasMarginTieBreak
}

public enum CombatPatternAction : byte
{
    Fire,
    Melee,
    Parry,
    Harpoon,
    LockOn
}

public readonly record struct CombatPatternSnapshot(
    int PerfectParryStreak,
    long HeadOrPartHits,
    long TotalPlayerHits,
    int PlayerCount,
    bool PatternReadDetected,
    long BranchCA,
    long BranchCB,
    long BranchDA,
    long BranchDB,
    long BranchFA,
    long BranchFB);

public readonly record struct CombatPatternDecision(
    bool IsPerfectParryStreak300,
    bool IsHeadOrPartFocusDominant,
    bool IsMultiPlayerAoeRequired,
    bool IsPatternReadDetected,
    bool IsBiasThresholdMet,
    CombatPatternBranch SelectedBranch,
    CombatPatternRule Rule,
    CombatPatternBranch BiasWinner,
    int PerfectParryStreak,
    long HeadOrPartHits,
    long TotalPlayerHits,
    int PlayerCount,
    double HeadOrPartFocusRatio,
    long BiasA,
    long BiasB,
    double BiasShare,
    double BiasMargin);

public static class CombatPatternRules
{
    public const int PerfectParryStreakThreshold = 300;
    public const int MultiplayerAoePlayerThreshold = 4;
    public const double DominanceThreshold = 0.60;

    public static CombatPatternDecision Evaluate(in CombatPatternSnapshot snapshot)
    {
        if (snapshot.PerfectParryStreak < 0 ||
            snapshot.HeadOrPartHits < 0 ||
            snapshot.TotalPlayerHits < snapshot.HeadOrPartHits ||
            snapshot.PlayerCount < 0 ||
            snapshot.BranchCA < 0 ||
            snapshot.BranchCB < 0 ||
            snapshot.BranchDA < 0 ||
            snapshot.BranchDB < 0 ||
            snapshot.BranchFA < 0 ||
            snapshot.BranchFB < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(snapshot), "Combat pattern metrics cannot be negative or inconsistent.");
        }

        double focusRatio = snapshot.TotalPlayerHits == 0
            ? 0.0
            : (double)snapshot.HeadOrPartHits / snapshot.TotalPlayerHits;
        bool perfectParryThresholdMet =
            snapshot.PerfectParryStreak >= PerfectParryStreakThreshold;
        bool focusDominant = snapshot.TotalPlayerHits > 0 &&
            focusRatio >= DominanceThreshold;
        bool multiplayerAoeRequired =
            snapshot.PlayerCount >= MultiplayerAoePlayerThreshold;

        BiasScore cBias = GetBiasScore(snapshot.BranchCA, snapshot.BranchCB);
        BiasScore dBias = GetBiasScore(snapshot.BranchDA, snapshot.BranchDB);
        BiasScore fBias = GetBiasScore(snapshot.BranchFA, snapshot.BranchFB);
        BiasScore biasWinner = cBias;
        CombatPatternBranch biasWinnerBranch = CombatPatternBranch.C;
        SelectGreaterMargin(dBias, CombatPatternBranch.D, ref biasWinner, ref biasWinnerBranch);
        SelectGreaterMargin(fBias, CombatPatternBranch.F, ref biasWinner, ref biasWinnerBranch);
        bool biasThresholdMet = cBias.IsQualified || dBias.IsQualified || fBias.IsQualified;
        if (!biasThresholdMet)
        {
            biasWinner = default;
            biasWinnerBranch = CombatPatternBranch.None;
        }

        CombatPatternBranch selectedBranch = CombatPatternBranch.None;
        CombatPatternRule rule = CombatPatternRule.None;
        if (perfectParryThresholdMet)
        {
            selectedBranch = CombatPatternBranch.D;
            rule = CombatPatternRule.PerfectParryStreak300;
        }
        else if (focusDominant && biasThresholdMet)
        {
            selectedBranch = CombatPatternBranch.C;
            rule = CombatPatternRule.HeadOrPartFocusBias;
        }
        else if (multiplayerAoeRequired)
        {
            selectedBranch = SelectAoeBranch(cBias, dBias);
            rule = CombatPatternRule.MultiplayerAoe;
        }
        else if (snapshot.PatternReadDetected)
        {
            selectedBranch = CombatPatternBranch.F;
            rule = CombatPatternRule.PatternRead;
        }
        else if (biasThresholdMet)
        {
            selectedBranch = biasWinnerBranch;
            rule = CombatPatternRule.BiasMarginTieBreak;
        }

        return new CombatPatternDecision(
            perfectParryThresholdMet,
            focusDominant,
            multiplayerAoeRequired,
            snapshot.PatternReadDetected,
            biasThresholdMet,
            selectedBranch,
            rule,
            biasWinnerBranch,
            snapshot.PerfectParryStreak,
            snapshot.HeadOrPartHits,
            snapshot.TotalPlayerHits,
            snapshot.PlayerCount,
            focusRatio,
            biasWinner.A,
            biasWinner.B,
            biasWinner.Share,
            biasWinner.Margin);
    }

    private static CombatPatternBranch SelectAoeBranch(BiasScore cBias, BiasScore dBias)
    {
        if (dBias.IsQualified && (!cBias.IsQualified || dBias.Margin > cBias.Margin))
            return CombatPatternBranch.D;

        return CombatPatternBranch.C;
    }

    private static void SelectGreaterMargin(
        BiasScore candidate,
        CombatPatternBranch candidateBranch,
        ref BiasScore winner,
        ref CombatPatternBranch winnerBranch)
    {
        if (candidate.IsQualified && (!winner.IsQualified || candidate.Margin > winner.Margin))
        {
            winner = candidate;
            winnerBranch = candidateBranch;
        }
    }

    private static BiasScore GetBiasScore(long a, long b)
    {
        double total = (double)a + b;
        if (total <= 0.0)
            return default;

        double share = (double)a / total;
        bool isQualified = share >= DominanceThreshold;
        return new BiasScore(a, b, share, isQualified ? share - DominanceThreshold : 0.0, isQualified);
    }

    private readonly record struct BiasScore(
        long A,
        long B,
        double Share,
        double Margin,
        bool IsQualified);
}

public partial class CombatPatternBinder : Node, ISynapseAgent
{
    private const float PlayerCountPollSeconds = 0.5f;
    private const int RepeatedActionSequenceLength = 3;
    private const int ActionHistoryLength = RepeatedActionSequenceLength * 2;
    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private static readonly StringName HeadNodeName = new("Head");
    private static readonly StringName BrokenPartNodeName = new("BrokenPart");

    private readonly Dictionary<ulong, int> _perfectParryStreaks = new();
    private readonly Dictionary<ulong, PlayerActionHistory> _playerActionHistories = new();
    private readonly long[] _biasA = new long[4];
    private readonly long[] _biasB = new long[4];
    private int _playerCount = 1;
    private long _headOrPartHits;
    private long _totalPlayerHits;
    private float _playerCountPollTimer;
    private bool _hasPublishedSignature;
    private DecisionSignature _publishedSignature;

    public string AgentName => "Combat_Pattern_Binder";
    public AgentBias Bias => AgentBias.Gameplay;
    public bool IsActive { get; set; } = true;

    public bool IsPerfectParryStreak300 { get; private set; }
    public bool IsHeadOrPartFocusDominant { get; private set; }
    public bool IsMultiPlayerAoeRequired { get; private set; }
    public bool IsPatternReadDetected { get; private set; }
    public bool IsBiasThresholdMet { get; private set; }
    public CombatPatternDecision CurrentDecision { get; private set; }

    public event Action<CombatPatternDecision>? DecisionChanged;

    [Signal]
    public delegate void DecisionIssuedEventHandler(string decisionJson);

    public void InitializeSynapse()
    {
        IsActive = true;
        RefreshPlayerCount();
        EvaluateAndPublish();
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        if (!float.IsFinite((float)delta) || delta <= 0.0)
            return;

        _playerCountPollTimer += (float)delta;
        if (_playerCountPollTimer < PlayerCountPollSeconds)
            return;

        _playerCountPollTimer %= PlayerCountPollSeconds;
        if (RefreshPlayerCount())
            EvaluateAndPublish();
    }

    public void RecordPerfectParry(PlayerController player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!TryGetLivePlayerId(player, out ulong playerId))
            return;

        int currentStreak = _perfectParryStreaks.GetValueOrDefault(playerId);
        if (currentStreak < int.MaxValue)
            currentStreak++;
        _perfectParryStreaks[playerId] = currentStreak;
        RecordBiasSample(CombatPatternBranch.D, favorsA: true);
    }

    public void RecordFailedParry(PlayerController player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!TryGetLivePlayerId(player, out ulong playerId))
            return;

        _perfectParryStreaks.Remove(playerId);
        RecordBiasSample(CombatPatternBranch.D, favorsA: false);
    }

    public void ResetPerfectParryStreak(PlayerController player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!TryGetLivePlayerId(player, out ulong playerId))
            return;
        if (_perfectParryStreaks.Remove(playerId))
            EvaluateAndPublish();
    }

    public void RecordPlayerAction(PlayerController player, CombatPatternAction action)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!Enum.IsDefined(action) || !TryGetLivePlayerId(player, out ulong playerId))
            return;
        if (!_playerActionHistories.TryGetValue(playerId, out PlayerActionHistory? history))
        {
            history = new PlayerActionHistory();
            _playerActionHistories.Add(playerId, history);
        }

        if (history.Record(action, out bool repeatedPattern))
        {
            if (repeatedPattern)
                IsPatternReadDetected = true;
            RecordBiasSample(CombatPatternBranch.F, repeatedPattern);
            return;
        }
        EvaluateAndPublish();
    }

    public void RecordPlayerHit(Node3D? source, Node collider)
    {
        ArgumentNullException.ThrowIfNull(collider);
        if (!IsPlayerSource(source))
            return;

        bool focusHit = IsHeadOrBrokenPart(collider);
        _totalPlayerHits = IncrementSaturated(_totalPlayerHits);
        if (focusHit)
            _headOrPartHits = IncrementSaturated(_headOrPartHits);
        RecordBiasSample(CombatPatternBranch.C, focusHit);
    }

    public void RecordBiasSample(CombatPatternBranch branch, bool favorsA)
    {
        if (branch != CombatPatternBranch.C &&
            branch != CombatPatternBranch.D &&
            branch != CombatPatternBranch.F)
            throw new ArgumentOutOfRangeException(nameof(branch));

        long[] counts = favorsA ? _biasA : _biasB;
        int branchIndex = (int)branch;
        counts[branchIndex] = IncrementSaturated(counts[branchIndex]);
        EvaluateAndPublish();
    }

    public void ForgetPlayer(PlayerController player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!TryGetLivePlayerId(player, out ulong playerId))
            return;
        bool changed = _perfectParryStreaks.Remove(playerId);
        changed |= _playerActionHistories.Remove(playerId);
        if (changed)
            EvaluateAndPublish();
    }

    public void ShutdownSynapse()
    {
        _perfectParryStreaks.Clear();
        _playerActionHistories.Clear();
        _headOrPartHits = 0;
        _totalPlayerHits = 0;
        Array.Clear(_biasA);
        Array.Clear(_biasB);
        IsPerfectParryStreak300 = false;
        IsHeadOrPartFocusDominant = false;
        IsMultiPlayerAoeRequired = false;
        IsPatternReadDetected = false;
        IsBiasThresholdMet = false;
        CurrentDecision = default;
        _hasPublishedSignature = false;
        DecisionChanged = null;
    }

    // PlayerController teardown guard: native probes (IsInstanceValid,
    // IsInsideTree, GetInstanceId) all throw ObjectDisposedException once
    // the instance is freed, so they cannot detect disposal. The player's
    // own _teardownStarted flag (set first thing in _ExitTree, before any
    // of this runs) is the only safe liveness signal post-teardown; the
    // managed instance id is only read while the player is alive.
    private static bool TryGetLivePlayerId(PlayerController player, out ulong playerId)
    {
        if (player.IsTeardownStarted)
        {
            playerId = 0;
            return false;
        }
        playerId = player.GetInstanceId();
        return true;
    }

    private bool RefreshPlayerCount()
    {
        int playerCount = Math.Max(1, GlobalManager.Instance.PlayerCount);
        if (playerCount == _playerCount)
            return false;

        _playerCount = playerCount;
        return true;
    }

    private void EvaluateAndPublish()
    {
        int maximumParryStreak = 0;
        foreach (int streak in _perfectParryStreaks.Values)
        {
            if (streak > maximumParryStreak)
                maximumParryStreak = streak;
        }

        var snapshot = new CombatPatternSnapshot(
            maximumParryStreak,
            _headOrPartHits,
            _totalPlayerHits,
            _playerCount,
            IsPatternReadDetected,
            _biasA[(int)CombatPatternBranch.C],
            _biasB[(int)CombatPatternBranch.C],
            _biasA[(int)CombatPatternBranch.D],
            _biasB[(int)CombatPatternBranch.D],
            _biasA[(int)CombatPatternBranch.F],
            _biasB[(int)CombatPatternBranch.F]);
        CombatPatternDecision decision = CombatPatternRules.Evaluate(snapshot);
        IsPerfectParryStreak300 = decision.IsPerfectParryStreak300;
        IsHeadOrPartFocusDominant = decision.IsHeadOrPartFocusDominant;
        IsMultiPlayerAoeRequired = decision.IsMultiPlayerAoeRequired;
        IsBiasThresholdMet = decision.IsBiasThresholdMet;
        CurrentDecision = decision;

        var signature = new DecisionSignature(
            decision.IsPerfectParryStreak300,
            decision.IsHeadOrPartFocusDominant,
            decision.IsMultiPlayerAoeRequired,
            decision.IsPatternReadDetected,
            decision.IsBiasThresholdMet,
            decision.SelectedBranch,
            decision.Rule,
            decision.BiasWinner);
        if (_hasPublishedSignature && signature == _publishedSignature)
            return;

        bool publishNeutralDecision =
            _hasPublishedSignature &&
            _publishedSignature.SelectedBranch != CombatPatternBranch.None;
        _hasPublishedSignature = true;
        _publishedSignature = signature;
        if (decision.SelectedBranch == CombatPatternBranch.None && !publishNeutralDecision)
            return;

        string decisionJson = JsonSerializer.Serialize(decision, ReportJsonOptions);
        DecisionChanged?.Invoke(decision);
        EmitSignal(SignalName.DecisionIssued, decisionJson);
        Orchestrator.Instance?.PublishCombatPatternDecision(decisionJson);
    }

    private static bool IsPlayerSource(Node3D? source)
    {
        Node? current = source;
        while (current is not null)
        {
            if (current is PlayerController)
                return true;
            current = current.GetParent();
        }

        return false;
    }

    private static bool IsHeadOrBrokenPart(Node collider)
    {
        Node? current = collider;
        while (current is not null)
        {
            if (current is EliteColossusWeakPoint ||
                current.Name == HeadNodeName ||
                current.Name == BrokenPartNodeName)
            {
                return true;
            }

            if (current.HasMeta("CombatFocusPart"))
            {
                string focusPart = current.GetMeta("CombatFocusPart").AsString();
                if (focusPart.Equals("head", StringComparison.OrdinalIgnoreCase) ||
                    focusPart.Equals("broken_part", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (current.HasMeta("IsBrokenPart") &&
                current.GetMeta("IsBrokenPart").AsBool())
            {
                return true;
            }

            current = current.GetParent();
        }

        return false;
    }

    private static long IncrementSaturated(long value) =>
        value == long.MaxValue ? value : value + 1;

    private readonly record struct DecisionSignature(
        bool PerfectParryStreak300,
        bool HeadOrPartFocusDominant,
        bool MultiplayerAoeRequired,
        bool PatternReadDetected,
        bool BiasThresholdMet,
        CombatPatternBranch SelectedBranch,
        CombatPatternRule Rule,
        CombatPatternBranch BiasWinner);

    private sealed class PlayerActionHistory
    {
        private readonly CombatPatternAction[] _actions = new CombatPatternAction[ActionHistoryLength];
        private int _nextIndex;
        private int _count;
        private int _actionsSinceLastSample;
        private bool _hasSampledWindow;

        public bool Record(CombatPatternAction action, out bool repeatedPattern)
        {
            repeatedPattern = false;
            _actions[_nextIndex] = action;
            _nextIndex = (_nextIndex + 1) % ActionHistoryLength;
            _count = Math.Min(_count + 1, ActionHistoryLength);
            if (_count < ActionHistoryLength)
                return false;

            if (_hasSampledWindow)
            {
                _actionsSinceLastSample++;
                if (_actionsSinceLastSample < ActionHistoryLength)
                    return false;
            }

            _hasSampledWindow = true;
            _actionsSinceLastSample = 0;
            for (int index = 0; index < RepeatedActionSequenceLength; index++)
            {
                int firstIndex = (_nextIndex + index) % ActionHistoryLength;
                int repeatedIndex =
                    (_nextIndex + index + RepeatedActionSequenceLength) % ActionHistoryLength;
                if (_actions[firstIndex] != _actions[repeatedIndex])
                    return true;
            }

            repeatedPattern = true;
            return true;
        }
    }
}
