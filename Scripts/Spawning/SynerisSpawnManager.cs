using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class SynerisSpawnManager : Node3D
{
    private const int MaxPendingSpawns = 64;

    [Export]
    public SynerisSpawnCatalog? Catalog { get; set; }

    [Export]
    public NodePath PlayerPath { get; set; } = new("../Player");

    [Export]
    public NodePath EntitiesParentPath { get; set; } = new("../Entities");

    [Export]
    public NodePath GameModeManagerPath { get; set; } = new("../GameModeManager");

    [Export(PropertyHint.Range, "0,1000,1")]
    public int MaximumTotalAlive { get; set; } = 48;

    [Export(PropertyHint.Range, "0.1,60.0,0.1")]
    public float InitialSpawnInterval { get; set; } = 5.0f;

    [Export(PropertyHint.Range, "1,200,1")]
    public float SpawnRadius { get; set; } = 24.0f;

    [Export(PropertyHint.Range, "0,50,0.1")]
    public float MinimumPlayerDistance { get; set; } = 12.0f;

    [Export(PropertyHint.Range, "1,64,1")]
    public int MaximumPendingSpawns { get; set; } = 16;

    private Node3D? _player;
    private Node3D? _entitiesParent;
    private Orchestrator? _orchestrator;
    private GameModeManager? _gameModeManager;
    private PackedScene? _loadedScene;
    private int _selectedDefinitionIndex = -1;
    private int _pendingSpawnCount;
    private float _spawnTimer;
    private bool _loadRequested;
    private Godot.Collections.Array<SynerisSpawnDefinition> _definitions = new();
    private bool[] _failedDefinitions = System.Array.Empty<bool>();

    public override void _Ready()
    {
        _definitions = Catalog?.Definitions ??
            throw new InvalidOperationException("SynerisSpawnManager requires a spawn catalog.");
        _player = GetNodeOrNull<Node3D>(PlayerPath);
        _entitiesParent = GetNodeOrNull<Node3D>(EntitiesParentPath);
        _orchestrator = GetNodeOrNull<Orchestrator>("/root/Orchestrator");
        _gameModeManager = GetNodeOrNull<GameModeManager>(GameModeManagerPath);

        if (_player is null || _entitiesParent is null || _orchestrator is null ||
            _gameModeManager is null)
        {
            throw new InvalidOperationException(
                "SynerisSpawnManager requires player, entities parent, game mode, and Orchestrator nodes.");
        }

        if (_definitions.Count == 0)
        {
            throw new InvalidOperationException(
                "SynerisSpawnManager requires at least one SynerisSpawnDefinition.");
        }

        _failedDefinitions = new bool[_definitions.Count];
        for (int i = 0; i < _definitions.Count; i++)
        {
            SynerisSpawnDefinition definition = _definitions[i];
            if (string.IsNullOrWhiteSpace(definition.ScenePath) ||
                !ResourceLoader.Exists(definition.ScenePath, "PackedScene"))
            {
                throw new InvalidOperationException(
                    $"Spawn definition {i} has an invalid PackedScene path: '{definition.ScenePath}'.");
            }

            definition.MaximumAlive = Mathf.Max(1, definition.MaximumAlive);
            definition.Weight = Mathf.Max(0.01f, definition.Weight);
            definition.MinimumTension = Mathf.Clamp(definition.MinimumTension, 0.0f, 1.0f);
        }

        MaximumPendingSpawns = Mathf.Clamp(MaximumPendingSpawns, 1, MaxPendingSpawns);
        SpawnRadius = Mathf.Max(SpawnRadius, 0.0f);
        MinimumPlayerDistance = Mathf.Clamp(MinimumPlayerDistance, 0.0f, SpawnRadius);
        _spawnTimer = Mathf.Max(0.0f, InitialSpawnInterval);
    }

    public override void _Process(double delta)
    {
        if (_orchestrator is null || _player is null || _entitiesParent is null)
        {
            return;
        }

        P2PNetworkManager? network = P2PNetworkManager.Instance;
        if (network is { IsNetworkActive: true, IsHost: false } ||
            _gameModeManager?.CurrentMode == GameMode.Campaign)
        {
            return;
        }

        SynerisDirector? director = _orchestrator.Director;
        if (director is null)
        {
            return;
        }

        _spawnTimer -= (float)delta;
        if (_spawnTimer > 0.0f)
        {
            return;
        }

        float tension = director.Tension.Value;
        _spawnTimer = director.GetSpawnInterval();
        int desiredThreats = Mathf.Min(director.GetThreatBudget(), MaximumTotalAlive);
        int alive = GetTree().GetNodeCountInGroup("SynerisSpawned");

        bool requestedSpawn = _pendingSpawnCount > 0;
        if ((!requestedSpawn && alive >= desiredThreats) || alive >= MaximumTotalAlive)
        {
            return;
        }

        if (_loadedScene is null)
        {
            if (_selectedDefinitionIndex < 0)
            {
                _selectedDefinitionIndex = SelectDefinition(tension);
            }

            if (_selectedDefinitionIndex < 0)
            {
                return;
            }

            if (!PollSelectedSceneLoad())
            {
                return;
            }
        }

        SpawnLoadedUnit();
    }

    public bool RequestSpawn(int count = 1)
    {
        if (count <= 0 || count > MaximumPendingSpawns - _pendingSpawnCount)
        {
            GD.PushWarning(
                $"SynerisSpawnManager rejected request for {count}; pending capacity is {MaximumPendingSpawns}.");
            return false;
        }

        _pendingSpawnCount += count;
        _spawnTimer = 0.0f;
        return true;
    }

    private int SelectDefinition(float tension)
    {
        float totalWeight = 0.0f;
        for (int i = 0; i < _definitions.Count; i++)
        {
            SynerisSpawnDefinition definition = _definitions[i];
            if (!IsAllowedForMode(definition.Category) ||
                _failedDefinitions[i] || tension < definition.MinimumTension ||
                CountAlive(i) >= definition.MaximumAlive)
            {
                continue;
            }

            totalWeight += definition.Weight;
        }

        if (totalWeight <= 0.0f)
        {
            return -1;
        }

        float selectedWeight = GD.Randf() * totalWeight;
        for (int i = 0; i < _definitions.Count; i++)
        {
            SynerisSpawnDefinition definition = _definitions[i];
            if (!IsAllowedForMode(definition.Category) ||
                _failedDefinitions[i] || tension < definition.MinimumTension ||
                CountAlive(i) >= definition.MaximumAlive)
            {
                continue;
            }

            selectedWeight -= definition.Weight;
            if (selectedWeight <= 0.0f)
            {
                return i;
            }
        }

        return -1;
    }

    private int CountAlive(int definitionIndex)
    {
        return GetTree().GetNodeCountInGroup(GetDefinitionGroup(definitionIndex));
    }

    private bool PollSelectedSceneLoad()
    {
        if (_selectedDefinitionIndex < 0)
        {
            return false;
        }

        string path = _definitions[_selectedDefinitionIndex].ScenePath;
        if (!_loadRequested)
        {
            Error requestResult = ResourceLoader.LoadThreadedRequest(
                path, "PackedScene", useSubThreads: true);

            if (requestResult != Error.Ok)
            {
                FailSelectedLoad($"Could not start threaded load (error: {requestResult}).");
                return false;
            }

            _loadRequested = true;
            return false;
        }

        ResourceLoader.ThreadLoadStatus status = ResourceLoader.LoadThreadedGetStatus(path);
        if (status == ResourceLoader.ThreadLoadStatus.InProgress)
        {
            return false;
        }

        if (status != ResourceLoader.ThreadLoadStatus.Loaded)
        {
            FailSelectedLoad($"Threaded load failed (status: {status}).");
            return false;
        }

        _loadedScene = ResourceLoader.LoadThreadedGet(path) as PackedScene;
        if (_loadedScene is null)
        {
            FailSelectedLoad("Loaded resource is not a PackedScene.");
            return false;
        }

        _loadRequested = false;
        return true;
    }

    private void SpawnLoadedUnit()
    {
        if (_loadedScene is null || _player is null || _entitiesParent is null ||
            _selectedDefinitionIndex < 0)
        {
            throw new InvalidOperationException("SynerisSpawnManager is not ready to instantiate.");
        }

        SynerisSpawnDefinition definition = _definitions[_selectedDefinitionIndex];
        Node instance = _loadedScene.Instantiate();
        if (instance is not Node3D unit)
        {
            instance.QueueFree();
            FailSelectedLoad("Spawned scene root must inherit Node3D.");
            return;
        }

        if (definition.UnitProfile is not null)
        {
            if (unit is not MobileEntityController mobileUnit)
            {
                unit.QueueFree();
                FailSelectedLoad(
                    $"Scene '{definition.ScenePath}' has a profile but its root is not a MobileEntityController.");
                return;
            }

            mobileUnit.Configure(definition.UnitProfile);
        }

        unit.AddToGroup("SynerisSpawned");
        unit.AddToGroup(GetDefinitionGroup(_selectedDefinitionIndex));
        unit.AddToGroup($"SynerisSpawnCategory:{definition.Category}");
        _entitiesParent.AddChild(unit);
        unit.GlobalPosition = GetSpawnPosition(_player.GlobalPosition);

        _pendingSpawnCount = Mathf.Max(0, _pendingSpawnCount - 1);
        _loadedScene = null;
        _selectedDefinitionIndex = -1;
    }

    private Vector3 GetSpawnPosition(Vector3 center)
    {
        float angle = GD.Randf() * Mathf.Tau;
        float minDistanceSquared = MinimumPlayerDistance * MinimumPlayerDistance;
        float radius = Mathf.Sqrt(
            GD.Randf() * (SpawnRadius * SpawnRadius - minDistanceSquared) +
            minDistanceSquared);
        return center + new Vector3(Mathf.Cos(angle) * radius, 0.0f, Mathf.Sin(angle) * radius);
    }

    private static StringName GetDefinitionGroup(int definitionIndex)
    {
        return $"SynerisSpawnDefinition:{definitionIndex}";
    }

    private bool IsAllowedForMode(SynerisSpawnCategory category)
    {
        return _gameModeManager?.CurrentMode switch
        {
            GameMode.Campaign => category == SynerisSpawnCategory.StandardEnemy,
            GameMode.HordeSurvival => category != SynerisSpawnCategory.Vehicle,
            GameMode.OpenWorldPvPvPvE => true,
            _ => false
        };
    }

    private void FailSelectedLoad(string reason)
    {
        int failedIndex = _selectedDefinitionIndex;
        string path = failedIndex >= 0
            ? _definitions[failedIndex].ScenePath
            : "(unknown)";
        GD.PushError($"SynerisSpawnManager: {reason} Scene: '{path}'.");
        if (failedIndex >= 0)
        {
            _failedDefinitions[failedIndex] = true;
        }

        _loadedScene = null;
        _loadRequested = false;
        _selectedDefinitionIndex = -1;
    }
}
