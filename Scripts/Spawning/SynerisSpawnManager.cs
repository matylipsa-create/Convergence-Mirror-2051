using System;
using System.Collections.Generic;
using Godot;
using Sinerys.Vision.Core.Pooling;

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

    [Export(PropertyHint.Range, "0,256,1")]
    public int InitialPoolSizePerDefinition { get; set; } = 4;

    [Export(PropertyHint.Range, "1,512,1")]
    public int MaximumPooledPerDefinition { get; set; } = 32;

    private Node3D? _player;
    private Node3D? _entitiesParent;
    private Orchestrator? _orchestrator;
    private GameModeManager? _gameModeManager;
    private int _pendingSpawnCount;
    private float _spawnTimer;
    private Godot.Collections.Array<SynerisSpawnDefinition> _definitions = new();
    private DefinitionPool[] _definitionPools = Array.Empty<DefinitionPool>();
    private int _totalAliveCount;
    private float[] _cumulativeWeights = Array.Empty<float>();
    private int _eligibleCount;
    private int[] _eligibleIndices = Array.Empty<int>();

    public int TotalAliveCount => _totalAliveCount;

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

        int definitionCount = _definitions.Count;
        _definitionPools = new DefinitionPool[definitionCount];
        _cumulativeWeights = new float[definitionCount];
        _eligibleIndices = new int[definitionCount];

        for (int i = 0; i < definitionCount; i++)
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

            _definitionPools[i] = BuildDefinitionPool(i, definition);
        }

        MaximumPendingSpawns = Mathf.Clamp(MaximumPendingSpawns, 1, MaxPendingSpawns);
        SpawnRadius = Mathf.Max(SpawnRadius, 0.0f);
        MinimumPlayerDistance = Mathf.Clamp(MinimumPlayerDistance, 0.0f, SpawnRadius);
        _spawnTimer = Mathf.Max(0.0f, InitialSpawnInterval);
    }

    public override void _ExitTree()
    {
        for (int i = 0; i < _definitionPools.Length; i++)
        {
            _definitionPools[i].Pool?.ReleaseAll();
            _definitionPools[i].Pool?.ClearAvailable();
        }
    }

    public override void _Process(double delta)
    {
        if (_orchestrator is null || _player is null || _entitiesParent is null)
            return;

        P2PNetworkManager? network = P2PNetworkManager.Instance;
        if (network is { IsNetworkActive: true, IsHost: false } ||
            _gameModeManager?.CurrentMode == GameMode.Campaign)
            return;

        SynerisDirector? director = _orchestrator.Director;
        if (director is null)
            return;

        _spawnTimer -= (float)delta;
        if (_spawnTimer > 0.0f)
            return;

        float tension = director.Tension.Value;
        _spawnTimer = director.GetSpawnInterval();
        int desiredThreats = Mathf.Min(director.GetThreatBudget(), MaximumTotalAlive);

        if (_totalAliveCount >= MaximumTotalAlive)
            return;

        bool hasPending = _pendingSpawnCount > 0;
        if (!hasPending && _totalAliveCount >= desiredThreats)
            return;

        int definitionIndex = SelectDefinition(tension);
        if (definitionIndex < 0)
            return;

        DefinitionPool defPool = _definitionPools[definitionIndex];
        if (!defPool.IsSceneLoaded)
        {
            defPool.PollSceneLoad();
            if (!defPool.IsSceneLoaded)
                return;
        }

        SpawnPooledUnit(definitionIndex);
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

    public void DespawnAll()
    {
        _pendingSpawnCount = 0;
        for (int i = 0; i < _definitionPools.Length; i++)
        {
            _definitionPools[i].Pool?.ReleaseAll();
        }
        _totalAliveCount = 0;
    }

    private int SelectDefinition(float tension)
    {
        _eligibleCount = 0;
        float totalWeight = 0.0f;

        for (int i = 0; i < _definitions.Count; i++)
        {
            SynerisSpawnDefinition definition = _definitions[i];
            if (!IsAllowedForMode(definition.Category) ||
                _definitionPools[i].Failed ||
                tension < definition.MinimumTension ||
                _definitionPools[i].AliveCount >= definition.MaximumAlive)
                continue;

            totalWeight += definition.Weight;
            _cumulativeWeights[_eligibleCount] = totalWeight;
            _eligibleIndices[_eligibleCount] = i;
            _eligibleCount++;
        }

        if (_eligibleCount == 0 || totalWeight <= 0.0f)
            return -1;

        float selectedWeight = GD.Randf() * totalWeight;
        for (int i = 0; i < _eligibleCount; i++)
        {
            if (selectedWeight <= _cumulativeWeights[i])
                return _eligibleIndices[i];
        }

        return _eligibleIndices[_eligibleCount - 1];
    }

    private void SpawnPooledUnit(int definitionIndex)
    {
        if (_player is null || _entitiesParent is null)
            return;

        DefinitionPool defPool = _definitionPools[definitionIndex];
        if (defPool.Pool is null)
            return;

        Node3D unit = defPool.Pool.Acquire();
        SynerisSpawnDefinition definition = _definitions[definitionIndex];

        if (definition.UnitProfile is not null && unit is MobileEntityController mobileUnit)
            mobileUnit.Configure(definition.UnitProfile);

        unit.GlobalPosition = GetSpawnPosition(_player.GlobalPosition);
        _pendingSpawnCount = Mathf.Max(0, _pendingSpawnCount - 1);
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

    private DefinitionPool BuildDefinitionPool(int index, SynerisSpawnDefinition definition)
    {
        var defPool = new DefinitionPool
        {
            ScenePath = definition.ScenePath,
            AliveCount = 0,
            Failed = false,
            LoadRequested = false,
            LoadedScene = null,
        };

        ObjectPool<Node3D>? pool = null;
        pool = new ObjectPool<Node3D>(
            () => CreatePooledUnit(index),
            unit => OnUnitAcquired(index, unit),
            unit => OnUnitReleased(index, unit),
            initialCapacity: 0,
            maxRetained: MaximumPooledPerDefinition);
        defPool.Pool = pool;
        return defPool;
    }

    private Node3D CreatePooledUnit(int definitionIndex)
    {
        DefinitionPool defPool = _definitionPools[definitionIndex];
        if (!defPool.IsSceneLoaded)
            defPool.PollSceneLoad();

        if (defPool.LoadedScene is null)
            throw new InvalidOperationException(
                $"SynerisSpawnManager cannot create unit for definition {definitionIndex}: scene not loaded.");

        Node instance = defPool.LoadedScene.Instantiate();
        if (instance is not Node3D unit)
        {
            instance.QueueFree();
            defPool.Failed = true;
            throw new InvalidOperationException(
                $"Spawn definition {definitionIndex} scene root must inherit Node3D.");
        }

        SynerisSpawnDefinition definition = _definitions[definitionIndex];
        unit.AddToGroup("SynerisSpawned");
        unit.AddToGroup($"SynerisSpawnDefinition:{definitionIndex}");
        unit.AddToGroup($"SynerisSpawnCategory:{definition.Category}");

        if (definition.UnitProfile is not null && unit is MobileEntityController mobileUnit)
            mobileUnit.Configure(definition.UnitProfile);

        _entitiesParent?.AddChild(unit);
        return unit;
    }

    private void OnUnitAcquired(int definitionIndex, Node3D unit)
    {
        _definitionPools[definitionIndex].AliveCount++;
        _totalAliveCount++;

        if (unit is MobileEntityController mobileUnit)
        {
            mobileUnit.SetPoolActive(true);
            mobileUnit.ResetForPool();
            mobileUnit.PoolReturnHandler = leased => _definitionPools[definitionIndex].Pool?.Release(leased);
        }
    }

    private void OnUnitReleased(int definitionIndex, Node3D unit)
    {
        _definitionPools[definitionIndex].AliveCount--;
        _totalAliveCount--;

        if (unit is MobileEntityController mobileUnit)
        {
            mobileUnit.PoolReturnHandler = null;
            mobileUnit.ResetForPool();
            mobileUnit.SetPoolActive(false);
        }
    }

    private struct DefinitionPool
    {
        public string ScenePath;
        public ObjectPool<Node3D>? Pool;
        public PackedScene? LoadedScene;
        public bool LoadRequested;
        public bool Failed;
        public int AliveCount;

        public bool IsSceneLoaded => LoadedScene is not null;

        public void PollSceneLoad()
        {
            if (LoadedScene is not null || Failed)
                return;

            if (!LoadRequested)
            {
                Error requestResult = ResourceLoader.LoadThreadedRequest(
                    ScenePath, "PackedScene", useSubThreads: true);
                if (requestResult != Error.Ok)
                {
                    GD.PushError(
                        $"SynerisSpawnManager: Could not start threaded load for '{ScenePath}' (error: {requestResult}).");
                    Failed = true;
                    return;
                }
                LoadRequested = true;
                return;
            }

            ResourceLoader.ThreadLoadStatus status = ResourceLoader.LoadThreadedGetStatus(ScenePath);
            if (status == ResourceLoader.ThreadLoadStatus.InProgress)
                return;

            if (status != ResourceLoader.ThreadLoadStatus.Loaded)
            {
                GD.PushError(
                    $"SynerisSpawnManager: Threaded load failed for '{ScenePath}' (status: {status}).");
                Failed = true;
                return;
            }

            LoadedScene = ResourceLoader.LoadThreadedGet(ScenePath) as PackedScene;
            if (LoadedScene is null)
            {
                GD.PushError($"SynerisSpawnManager: Loaded resource is not a PackedScene: '{ScenePath}'.");
                Failed = true;
            }
        }
    }
}
