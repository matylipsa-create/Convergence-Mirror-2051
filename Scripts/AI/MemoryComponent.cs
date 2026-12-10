using System;
using Godot;
using Convergence.Core;
using Convergence.Progression;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class MemoryComponent : Node
{
    public const int Capacity = 20;
    private readonly MemoryEvent[] _events = new MemoryEvent[Capacity];
    private int _nextIndex;
    private int _count;
    private EnemyController? _enemy;
    private WeatherSystem? _weather;
    private Node3D? _player;
    private PathSystem? _pathSystem;
    private PathSystem? _localizedPathSystem;
    private EnemyStudyProfile? _studyProfile;
    private string _localizedBehavior = string.Empty;
    private string _localizedSignal = string.Empty;
    private string _localizedPath = string.Empty;
    private float _playerLookupTimer;
    private float _previousHealth;
    private bool _playerWasNearby;
    private ulong _simulationUsec;
    private int _studyObservationCount;
    private readonly long[] _studyA = new long[3];
    private readonly long[] _studyB = new long[3];
    private bool _hasStudyLanguage;
    private PathType? _localizedPathType;
    private string _localizedLocale = string.Empty;

    [Export(PropertyHint.Range, "1.0,100.0,1.0")]
    public float PlayerProximityRadius { get; set; } = 20.0f;

    public int Count => _count;
    public int StudyObservationCount => _studyObservationCount;
    public EnemyStudyDecision StudyDecision { get; private set; }
    public string StudiedRoute => _studyProfile?.GetRoute(StudyDecision.SelectedBranch) ?? string.Empty;
    public string LocalizedStudyBehavior => _localizedBehavior;
    public string LocalizedStudySignal => _localizedSignal;
    public string LocalizedPath => _localizedPath;

    public void ConfigureStudy(EnemyStudyProfile? profile)
    {
        _studyProfile = profile;
        _localizedBehavior = profile is null
            ? string.Empty
            : EnemyStudyCatalog.GetLocalizedText(profile.BehaviorKey);
        _localizedSignal = profile is null
            ? string.Empty
            : EnemyStudyCatalog.GetLocalizedText(profile.LanguageKey);
        _hasStudyLanguage = profile is not null;
        EvaluateStudyDecision();
    }

    public void Bind(EnemyController enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        if (_enemy == enemy)
            return;

        Unbind();
        _enemy = enemy;
        _previousHealth = _enemy.CurrentHealth;
        _pathSystem = AIOrchestrator.Instance?.PathProgression;
        RefreshLocalizedPath();
        if (_studyProfile is null)
        {
            string? movementProfile = _enemy.ProfileData?.MovementProfile;
            if (!string.IsNullOrWhiteSpace(movementProfile) &&
                EnemyStudyCatalog.TryGet(movementProfile, out EnemyStudyProfile? studyProfile))
            {
                ConfigureStudy(studyProfile);
            }
            else
            {
                EvaluateStudyDecision();
            }
        }
        EvaluateStudyDecision();
        _enemy.HealthChanged += OnHealthChanged;
        _weather = WeatherSystem.Instance;
        if (_weather is not null)
        {
            _weather.WeatherChanged += OnWeatherChanged;
            RecordWeather(_weather.CurrentWeather);
        }
    }

    public override void _Process(double delta)
    {
        if (delta > 0.0)
            _simulationUsec += (ulong)(delta * 1_000_000.0);

        if (_enemy is null || !GodotObject.IsInstanceValid(_enemy) || !_enemy.IsInsideTree())
            return;

        if (_player is null || !GodotObject.IsInstanceValid(_player))
        {
            _playerLookupTimer -= (float)delta;
            if (_playerLookupTimer <= 0.0f)
            {
                _player = _enemy.GetTree().GetFirstNodeInGroup("Player") as Node3D;
                _playerLookupTimer = 0.5f;
            }
        }

        bool nearby = _player is not null &&
            _enemy.GlobalPosition.DistanceSquaredTo(_player.GlobalPosition) <=
            PlayerProximityRadius * PlayerProximityRadius;
        if (nearby && !_playerWasNearby)
        {
            RecordPlayerNearby(_enemy.GlobalPosition.DistanceTo(_player!.GlobalPosition),
                new StringName(_player.Name.ToString()));
        }

        _playerWasNearby = nearby;
    }

    public override void _ExitTree()
    {
        Unbind();
    }

    private void Unbind()
    {
        if (_enemy is not null && GodotObject.IsInstanceValid(_enemy))
            _enemy.HealthChanged -= OnHealthChanged;
        if (_weather is not null && GodotObject.IsInstanceValid(_weather))
            _weather.WeatherChanged -= OnWeatherChanged;
        _enemy = null;
        _weather = null;
        _pathSystem = null;
        _localizedPathSystem = null;
        _localizedPathType = null;
        _localizedLocale = string.Empty;
        _localizedPath = string.Empty;
    }

    internal void ResetForPool()
    {
        Array.Clear(_events);
        _nextIndex = 0;
        _count = 0;
        _simulationUsec = 0;
        _player = null;
        _playerLookupTimer = 0.0f;
        _playerWasNearby = false;
        _studyObservationCount = 0;
        Array.Clear(_studyA);
        Array.Clear(_studyB);
        _previousHealth = _enemy?.CurrentHealth ?? 0.0f;
        RefreshLocalizedPath();
        EvaluateStudyDecision();
    }

    public void RecordDamage(float amount) =>
        Record(MemoryEventKind.DamageTaken, amount, new StringName("unspecified"));

    public void RecordDamage(float amount, StringName sourceId) =>
        Record(MemoryEventKind.DamageTaken, amount, sourceId);

    public void RecordAllyDown() =>
        Record(MemoryEventKind.AllyDown, 1.0f, new StringName("unspecified"));

    public void RecordAllyDown(StringName allyId) =>
        Record(MemoryEventKind.AllyDown, 1.0f, allyId);

    public void RecordPlayerNearby(float distance) =>
        RecordPlayerNearby(distance, new StringName("unspecified"));

    public void RecordPlayerNearby(float distance, StringName playerId)
    {
        if (!float.IsFinite(distance) || distance < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(distance));
        Record(MemoryEventKind.PlayerNearby, distance, playerId);
    }

    public void RecordWeather(WeatherCondition condition)
    {
        if (!Enum.IsDefined(condition))
            throw new ArgumentOutOfRangeException(nameof(condition));
        Record(MemoryEventKind.Weather, (float)condition, new StringName(condition.ToString()));
    }

    public MemoryEvent GetRecentEvent(int newestFirstIndex)
    {
        if ((uint)newestFirstIndex >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(newestFirstIndex));

        int index = (_nextIndex - 1 - newestFirstIndex + Capacity) % Capacity;
        return _events[index];
    }

    public float GetPriorityModifier(GambitAction action)
    {
        float modifier = 0.0f;
        for (int index = 0; index < _count; index++)
        {
            MemoryEvent memoryEvent = GetRecentEvent(index);
            float ageSeconds = memoryEvent.TimestampUsec <= _simulationUsec
                ? (_simulationUsec - memoryEvent.TimestampUsec) / 1_000_000.0f
                : 0.0f;
            float weight = Mathf.Exp(-ageSeconds / 30.0f);
            modifier += memoryEvent.Kind switch
            {
                MemoryEventKind.DamageTaken when action is GambitAction.TakeCover or GambitAction.UseMedkit =>
                    Mathf.Clamp(memoryEvent.Value / 50.0f, 0.0f, 1.5f) * weight,
                MemoryEventKind.AllyDown when action is GambitAction.TakeCover or GambitAction.EscortVip =>
                    0.75f * weight,
                MemoryEventKind.PlayerNearby when action is GambitAction.AttackNearbyEnemy or GambitAction.AttackSingleEnemy =>
                    0.5f * weight,
                MemoryEventKind.Weather when action == GambitAction.TakeCover &&
                    (WeatherCondition)(int)memoryEvent.Value is WeatherCondition.Fog or WeatherCondition.Storm or WeatherCondition.Night =>
                    0.25f * weight,
                _ => 0.0f
            };
        }

        return Mathf.Clamp(modifier, 0.0f, 2.0f);
    }

    public GambitContext ApplyTo(GambitContext context) => context with { Memory = this };

    private void Record(MemoryEventKind kind, float value, StringName sourceId)
    {
        if (!float.IsFinite(value) || value < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(value));

        _events[_nextIndex] = new MemoryEvent(kind, value, sourceId, _simulationUsec);
        _nextIndex = (_nextIndex + 1) % Capacity;
        _count = Math.Min(Capacity, _count + 1);
        RecordStudyObservation(kind);
    }

    private void OnHealthChanged(float current, float maximum)
    {
        if (current < _previousHealth)
            RecordDamage(_previousHealth - current);
        _previousHealth = current;
    }

    private void OnWeatherChanged(int condition)
    {
        if (Enum.IsDefined(typeof(WeatherCondition), condition))
            RecordWeather((WeatherCondition)condition);
    }

    private void RecordStudyObservation(MemoryEventKind kind)
    {
        if (_studyProfile is null)
            return;

        RefreshLocalizedPath();
        if (_studyObservationCount < int.MaxValue)
            _studyObservationCount++;
        EnemyStudyBranch selected = _pathSystem?.CurrentPath switch
        {
            PathType.White => EnemyStudyBranch.C,
            PathType.Dark => EnemyStudyBranch.D,
            PathType.Grey => EnemyStudyBranch.F,
            _ => kind switch
            {
                MemoryEventKind.PlayerNearby => EnemyStudyBranch.C,
                MemoryEventKind.DamageTaken => EnemyStudyBranch.D,
                _ => EnemyStudyBranch.F
            }
        };

        for (int index = 0; index < 3; index++)
        {
            EnemyStudyBranch branch = (EnemyStudyBranch)(index + 1);
            if (selected == branch)
                _studyA[index] = IncrementSaturated(_studyA[index]);
            else
                _studyB[index] = IncrementSaturated(_studyB[index]);
        }

        EvaluateStudyDecision();
    }

    private void RefreshLocalizedPath()
    {
        PathType? currentPath = _pathSystem?.CurrentPath;
        string locale = _pathSystem is null ? string.Empty : TranslationServer.GetLocale();
        if (ReferenceEquals(_localizedPathSystem, _pathSystem) &&
            _localizedPathType == currentPath &&
            string.Equals(_localizedLocale, locale, StringComparison.Ordinal))
        {
            return;
        }

        _localizedPathSystem = _pathSystem;
        _localizedPathType = currentPath;
        _localizedLocale = locale;
        _localizedPath = _pathSystem is null
            ? string.Empty
            : EnemyStudyCatalog.GetLocalizedText(
                _pathSystem.GetPathLanguageKey(currentPath!.Value),
                locale);
    }

    private void EvaluateStudyDecision()
    {
        string? movementProfile = _enemy?.ProfileData?.MovementProfile;
        bool hasMovementProfile = _studyProfile is not null &&
            string.Equals(
                movementProfile,
                _studyProfile.MovementProfile,
                StringComparison.OrdinalIgnoreCase);
        bool hasStudyObservation = _studyProfile is not null &&
            _studyObservationCount >= _studyProfile.RequiredObservations;

        StudyDecision = EnemyStudyRules.Evaluate(
            _studyProfile is not null,
            hasMovementProfile,
            hasStudyObservation,
            _hasStudyLanguage,
            new EnemyStudyBiasSnapshot(
                _studyA[0], _studyB[0],
                _studyA[1], _studyB[1],
                _studyA[2], _studyB[2]));
    }

    private static long IncrementSaturated(long value) =>
        value == long.MaxValue ? value : value + 1;
}
