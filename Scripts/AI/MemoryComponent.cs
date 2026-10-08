using System;
using Godot;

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
    private float _previousHealth;
    private bool _playerWasNearby;
    private ulong _simulationUsec;

    [Export(PropertyHint.Range, "1.0,100.0,1.0")]
    public float PlayerProximityRadius { get; set; } = 20.0f;

    public int Count => _count;

    public void Bind(EnemyController enemy)
    {
        ArgumentNullException.ThrowIfNull(enemy);
        if (_enemy == enemy)
            return;

        Unbind();
        _enemy = enemy;
        _previousHealth = _enemy.CurrentHealth;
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
            _player = _enemy.GetTree().GetFirstNodeInGroup("Player") as Node3D;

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
}
