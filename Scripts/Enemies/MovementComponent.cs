using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class MovementComponent : Node
{
    private EnemyController? _enemy;
    private MovementProfile? _profile;
    private float _pauseRemaining;
    private float _pauseClock;
    private float _glitchClock;
    private float _glitchSign = 1.0f;
    private float _resolvedSpeed;
    private float _resolvedTurnRate;
    private float _circleDirection = 1.0f;

    public MovementProfile? Profile => _profile;

    public override void _Ready()
    {
        _enemy = GetParent() as EnemyController
            ?? throw new System.InvalidOperationException("MovementComponent must be a child of EnemyController.");

        if (_profile is null && _enemy.ProfileData?.MovementProfile is { Length: > 0 } profileId)
            SetProfile(MovementProfileCatalog.Get(profileId));
        else
            ApplyToEnemy();
    }

    public void SetProfile(MovementProfile profile)
    {
        System.ArgumentNullException.ThrowIfNull(profile);
        if (!float.IsFinite(profile.Speed) || profile.Speed < 0.0f ||
            !float.IsFinite(profile.TurnRate) || profile.TurnRate < 0.0f ||
            profile.Aggression is < 1 or > 10 ||
            profile.Stability is < 1 or > 10 ||
            !IsValidRange(profile.SpeedRange) ||
            !IsValidRange(profile.TurnRateRange) ||
            !System.Enum.IsDefined(profile.Pause))
        {
            throw new System.ArgumentException("Movement profile contains invalid stats.", nameof(profile));
        }

        _profile = profile;
        if (_enemy is null && GetParent() is EnemyController parent)
            _enemy = parent;

        string enemyId = _enemy?.GetEnemyId() ?? profile.Id;
        uint identityHash = AppendStableHash(2166136261, enemyId);
        identityHash = AppendStableHash(identityHash, profile.Id);
        _circleDirection = (identityHash & 1u) == 0 ? 1.0f : -1.0f;
        _resolvedSpeed = ResolveDeterministicRange(
            profile.SpeedRange,
            profile.Speed,
            enemyId,
            profile.Id,
            "speed");
        _resolvedTurnRate = ResolveDeterministicRange(
            profile.TurnRateRange,
            profile.TurnRate,
            enemyId,
            profile.Id,
            "turnRate");

        ApplyToEnemy();
    }

    public void ApplyToEnemy()
    {
        if (_enemy is null || _profile is null)
            return;

        _enemy.MoveSpeed = _resolvedSpeed / 100.0f;
        _enemy.RotationSpeed = _resolvedTurnRate;
        _enemy.BaseAggression = _profile.Aggression / 5.0f;
        _enemy.MovementCircle = _profile.Circle;
        _enemy.Stability = _profile.Stability;
        _enemy.MovementGlitch = _profile.MovementGlitch;
        _enemy.ShockwaveStep = _profile.ShockwaveStep;
        _enemy.GroupBiasHigh = string.Equals(
            _profile.GroupBias,
            "HIGH",
            System.StringComparison.OrdinalIgnoreCase);
        _enemy.PauseDuration = _profile.Pause switch
        {
            MovementPause.Short => 0.5f,
            MovementPause.Medium => 1.25f,
            MovementPause.Long => 2.5f,
            _ => 0.0f
        };
    }

    internal void ResetForPool()
    {
        _pauseRemaining = 0.0f;
        _pauseClock = 0.0f;
        _glitchClock = 0.0f;
        _glitchSign = 1.0f;
        _circleDirection = ResolveFallbackCircleDirection();
    }

    internal void SetStableId(int stableId)
    {
        if (stableId <= 0)
            throw new System.ArgumentOutOfRangeException(nameof(stableId));

        _circleDirection = (stableId & 1) == 0 ? 1.0f : -1.0f;
    }

    public bool ShouldPause(float delta)
    {
        if (_profile is null || _profile.Pause == MovementPause.None)
            return false;

        _pauseClock += delta;
        if (_pauseRemaining > 0.0f)
        {
            _pauseRemaining = Mathf.Max(0.0f, _pauseRemaining - delta);
            return true;
        }

        float interval = _profile.Pause switch
        {
            MovementPause.Short => 6.0f,
            MovementPause.Medium => 4.0f,
            MovementPause.Long => 3.0f,
            _ => float.PositiveInfinity
        };
        if (_pauseClock >= interval)
        {
            _pauseClock = 0.0f;
            _pauseRemaining = _enemy?.PauseDuration ?? 0.0f;
        }

        return false;
    }

    public float GetMovementGlitch(float delta)
    {
        if (_profile?.MovementGlitch != true)
            return 0.0f;

        _glitchClock += delta;
        if (_glitchClock >= 0.2f)
        {
            _glitchClock = 0.0f;
            _glitchSign = -_glitchSign;
        }

        return _glitchSign * (1.0f - _profile.Stability / 10.0f) * 0.35f;
    }

    public float GetCircleDirection()
    {
        if (_profile?.Circle != true)
            return 0.0f;

        return _circleDirection;
    }

    private float ResolveFallbackCircleDirection()
    {
        if (_profile is null)
            return 1.0f;

        string enemyId = _enemy?.GetEnemyId() ?? _profile.Id;
        uint identityHash = AppendStableHash(2166136261, enemyId);
        identityHash = AppendStableHash(identityHash, _profile.Id);
        return (identityHash & 1u) == 0 ? 1.0f : -1.0f;
    }

    private static bool IsValidRange(float[]? range) =>
        range is null || (range.Length == 2 &&
            float.IsFinite(range[0]) && float.IsFinite(range[1]) &&
            range[0] > 0.0f && range[1] >= range[0]);

    private static float ResolveDeterministicRange(
        float[]? range,
        float fallback,
        string enemyId,
        string profileId,
        string parameter)
    {
        if (range is not { Length: 2 })
            return fallback;

        uint hash = 2166136261;
        hash = AppendStableHash(hash, enemyId);
        hash = AppendStableHash(hash, profileId);
        hash = AppendStableHash(hash, parameter);
        float normalized = hash / (float)uint.MaxValue;
        return range[0] + (range[1] - range[0]) * normalized;
    }

    private static uint AppendStableHash(uint hash, string value)
    {
        foreach (char character in value)
        {
            hash ^= character;
            hash *= 16777619;
        }

        hash ^= 0xFF;
        hash *= 16777619;
        return hash;
    }
}
