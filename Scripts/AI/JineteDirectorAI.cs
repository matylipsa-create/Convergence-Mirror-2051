using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;
using ConquerOfDarkness.Core;

namespace ConquerOfDarkness.AI;

public enum ExoType
{
    Light,
    Medium,
    Heavy
}

public enum JineteType
{
    Nightmare,
    Breeders,
    Reaper,
    Reverso
}

public interface IJineteTarget
{
    string PlayerId { get; }
    Vector3 GlobalPosition { get; }
    Vector3 LookDirection { get; }
    bool IsInCover { get; }
    bool IsCrouched { get; }
    bool IsSliding { get; }
    ExoType EquippedExoType { get; }
    int CurrentKills { get; }
    bool IsInsideAegisMecha { get; }
    void OnAntiCamperFlankTriggered(Vector3 spawnPoint);
}

public struct AntiCamperTracker
{
    public Vector3 LastPosition { get; set; }
    public float CampingTimer { get; set; }
    public bool IsMarkedAsCamper { get; set; }
}

[GlobalClass]
public partial class JineteDirectorAI : Node
{
    private const float CampingTimeThreshold = 8.0f;
    private const float CampingRadiusSquared = 9.0f;
    private const float CycleDurationSeconds = 180.0f;
    private const float AggressiveDurationSeconds = 30.0f;
    private const int AntiCamperMinionCount = 3;

    private readonly Dictionary<string, PlayerState> _players = new(StringComparer.Ordinal);
    private readonly List<IJineteTarget> _pendingAntiCamperTargets = new(16);
    private readonly RandomNumberGenerator _variantRandom = new();

    private Vector3 _arenaCenter;
    private JineteType _currentJinete;
    private bool _hasCurrentJinete;
    private bool _isStarted;
    private bool _jineteIsActive;
    private double _cycleTimeRemaining;
    private double _aggressiveTimeRemaining;

    [Export]
    public int RandomSeed { get; set; }

    [Export]
    public float ShockwaveRadius { get; private set; } = 12.0f;

    [Export]
    public float ShockwaveImpulse { get; private set; } = 18.0f;

    public event Action<JineteType, Vector3>? JineteSpawnRequested;
    public event Action<JineteType>? VariantRulesApplicationRequested;
    public event Action<JineteType, Vector3, float, float>? QuantumShockwaveRequested;
    public event Action<IJineteTarget, JineteType>? InitialAggroAttackRequested;
    public event Action<IJineteTarget, Vector3, int>? AntiCamperMinionWaveRequested;
    public event Action<JineteType, bool>? AggressiveModeChanged;

    public JineteType? CurrentJinete => _hasCurrentJinete ? _currentJinete : null;
    public bool IsAggressive => _isStarted && _aggressiveTimeRemaining > 0.0;

    public void StartDirector(Vector3 arenaCenter)
    {
        if (!IsFinite(arenaCenter))
        {
            ReportError("[JineteDirectorAI] Arena center must contain finite coordinates.");
            return;
        }

        _arenaCenter = arenaCenter;
        _isStarted = true;

        if (RandomSeed == 0)
        {
            _variantRandom.Randomize();
        }
        else
        {
            _variantRandom.Seed = unchecked((ulong)RandomSeed);
        }

        BeginNextCycle();
    }

    public bool RegisterTarget(IJineteTarget target, string loadoutJson)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target is not GodotObject targetObject || !GodotObject.IsInstanceValid(targetObject))
        {
            ReportError("[JineteDirectorAI] Target must be a valid Godot object.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(target.PlayerId))
        {
            ReportError("[JineteDirectorAI] Target PlayerId cannot be empty.");
            return false;
        }

        if (!TryReadExoType(loadoutJson, target.PlayerId, out ExoType exoType, out string error))
        {
            ReportError($"[JineteDirectorAI] Could not register '{target.PlayerId}': {error}");
            return false;
        }

        if (target.EquippedExoType != exoType)
        {
            ReportError($"[JineteDirectorAI] Loadout exo_type does not match '{target.PlayerId}'.");
            return false;
        }

        _players[target.PlayerId] = new PlayerState
        {
            Target = target,
            Tracker = new AntiCamperTracker { LastPosition = target.GlobalPosition }
        };
        return true;
    }

    public bool UnregisterTarget(string playerId)
    {
        return !string.IsNullOrWhiteSpace(playerId) && _players.Remove(playerId);
    }

    public void NotifyJineteDefeated()
    {
        if (!_isStarted || !_jineteIsActive)
        {
            return;
        }

        EndCurrentCycle();
        BeginNextCycle();
    }

    public IJineteTarget? SelectInitialAggroTarget(IEnumerable<IJineteTarget> activeTargets)
    {
        ArgumentNullException.ThrowIfNull(activeTargets);

        IJineteTarget? selectedTarget = null;
        float highestThreatScore = float.NegativeInfinity;
        foreach (IJineteTarget target in activeTargets)
        {
            if (target is null)
            {
                continue;
            }

            float threatScore = CalculatePlayerThreatScore(target);
            if (threatScore > highestThreatScore)
            {
                selectedTarget = target;
                highestThreatScore = threatScore;
            }
        }

        return selectedTarget;
    }

    public override void _Process(double delta)
    {
        if (!_isStarted || !double.IsFinite(delta) || delta <= 0.0)
        {
            return;
        }

        double previousAggressiveTime = _aggressiveTimeRemaining;
        _aggressiveTimeRemaining = Math.Max(0.0, _aggressiveTimeRemaining - delta);
        if (previousAggressiveTime > 0.0 && _aggressiveTimeRemaining == 0.0)
        {
            AggressiveModeChanged?.Invoke(_currentJinete, false);
        }

        _cycleTimeRemaining -= delta;
        if (_cycleTimeRemaining <= 0.0)
        {
            EndCurrentCycle();
            BeginNextCycle();
        }

        _pendingAntiCamperTargets.Clear();
        foreach (PlayerState state in _players.Values)
        {
            IJineteTarget target = state.Target;
            if (target is GodotObject targetObject && GodotObject.IsInstanceValid(targetObject))
            {
                UpdateCampingState(state, target, (float)delta);
            }
        }

        DispatchPendingAntiCamperWaves();
    }

    private void BeginNextCycle()
    {
        _currentJinete = (JineteType)_variantRandom.RandiRange(
            (int)JineteType.Nightmare,
            (int)JineteType.Reverso);
        _hasCurrentJinete = true;
        _jineteIsActive = true;
        _cycleTimeRemaining = CycleDurationSeconds;
        _aggressiveTimeRemaining = AggressiveDurationSeconds;

        JineteSpawnRequested?.Invoke(_currentJinete, _arenaCenter);
        VariantRulesApplicationRequested?.Invoke(_currentJinete);
        QuantumShockwaveRequested?.Invoke(
            _currentJinete,
            _arenaCenter,
            ShockwaveRadius,
            ShockwaveImpulse);

        IJineteTarget? target = SelectRegisteredInitialAggroTarget();
        if (target is not null)
        {
            InitialAggroAttackRequested?.Invoke(target, _currentJinete);
        }

        AggressiveModeChanged?.Invoke(_currentJinete, true);
    }

    private void EndCurrentCycle()
    {
        if (!_hasCurrentJinete)
        {
            return;
        }

        _jineteIsActive = false;
        _aggressiveTimeRemaining = 0.0;
        AggressiveModeChanged?.Invoke(_currentJinete, false);
    }

    private void UpdateCampingState(PlayerState state, IJineteTarget target, float delta)
    {
        AntiCamperTracker tracker = state.Tracker;
        Vector3 position = target.GlobalPosition;
        bool stationary = position.DistanceSquaredTo(tracker.LastPosition) < CampingRadiusSquared;
        bool defensive = target.IsInCover || target.IsCrouched;

        if (!target.IsSliding && stationary && defensive)
        {
            tracker.CampingTimer += delta;
            if (tracker.CampingTimer >= CampingTimeThreshold && !tracker.IsMarkedAsCamper)
            {
                tracker.IsMarkedAsCamper = true;
                _pendingAntiCamperTargets.Add(target);
            }
        }
        else
        {
            tracker.CampingTimer = 0.0f;
            tracker.LastPosition = position;
            tracker.IsMarkedAsCamper = false;
        }

        state.Tracker = tracker;
    }

    private void DispatchPendingAntiCamperWaves()
    {
        for (int index = 0; index < _pendingAntiCamperTargets.Count; index++)
        {
            IJineteTarget target = _pendingAntiCamperTargets[index];
            if (target is not GodotObject targetObject || !GodotObject.IsInstanceValid(targetObject))
            {
                continue;
            }

            Vector3 spawnPoint = GetBehindSpawnPoint(target, GetSpawnDistance(target.EquippedExoType));
            target.OnAntiCamperFlankTriggered(spawnPoint);
            AntiCamperMinionWaveRequested?.Invoke(target, spawnPoint, AntiCamperMinionCount);
        }

        _pendingAntiCamperTargets.Clear();
    }

    private IJineteTarget? SelectRegisteredInitialAggroTarget()
    {
        IJineteTarget? selectedTarget = null;
        float highestThreatScore = float.NegativeInfinity;
        foreach (PlayerState state in _players.Values)
        {
            IJineteTarget target = state.Target;
            if (target is not GodotObject targetObject || !GodotObject.IsInstanceValid(targetObject))
            {
                continue;
            }

            float score = CalculatePlayerThreatScore(target);
            if (score > highestThreatScore)
            {
                highestThreatScore = score;
                selectedTarget = target;
            }
        }

        return selectedTarget;
    }

    private static float CalculatePlayerThreatScore(IJineteTarget target)
    {
        float score = Math.Max(0, target.CurrentKills) * 10.0f;
        if (target.IsInsideAegisMecha)
        {
            score += 50.0f;
        }

        if (target.IsInCover)
        {
            score += 15.0f;
        }

        return score;
    }

    private static Vector3 GetBehindSpawnPoint(IJineteTarget target, float distance)
    {
        Vector3 direction = target.LookDirection;
        direction.Y = 0.0f;
        direction = direction.LengthSquared() < 0.0001f
            ? Vector3.Forward
            : direction.Normalized();
        return target.GlobalPosition - direction * distance;
    }

    private static float GetSpawnDistance(ExoType exoType)
    {
        return exoType switch
        {
            ExoType.Light => 4.0f,
            ExoType.Medium => 5.5f,
            ExoType.Heavy => 7.0f,
            _ => 5.5f
        };
    }

    private static bool TryReadExoType(
        string loadoutJson,
        string expectedPlayerId,
        out ExoType exoType,
        out string error)
    {
        exoType = default;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(loadoutJson))
        {
            error = "Loadout JSON is empty.";
            return false;
        }

        try
        {
            using JsonDocument document = JsonDocument.Parse(loadoutJson);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("player_id", out JsonElement playerId) ||
                playerId.ValueKind != JsonValueKind.String ||
                !string.Equals(playerId.GetString(), expectedPlayerId, StringComparison.Ordinal))
            {
                error = "Loadout player_id is missing or does not match the target.";
                return false;
            }

            if (!root.TryGetProperty("exo_type", out JsonElement exoTypeElement) ||
                exoTypeElement.ValueKind != JsonValueKind.String ||
                !Enum.TryParse(exoTypeElement.GetString(), ignoreCase: false, out exoType) ||
                !Enum.IsDefined(exoType))
            {
                error = "Loadout exo_type must be Light, Medium, or Heavy.";
                return false;
            }

            return true;
        }
        catch (JsonException exception)
        {
            error = $"Malformed loadout JSON: {exception.Message}";
            return false;
        }
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static void ReportError(string message)
    {
        GD.PushError(message);
        try
        {
            EventBus eventBus = EventBus.Instance;
            if (GodotObject.IsInstanceValid(eventBus))
            {
                eventBus.EmitErrorLogged(message);
            }
        }
        catch (InvalidOperationException)
        {
            GD.PushError("[JineteDirectorAI] EventBus is not initialized.");
        }
    }

    private sealed class PlayerState
    {
        public required IJineteTarget Target { get; init; }
        public AntiCamperTracker Tracker { get; set; }
    }
}
