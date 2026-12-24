using System;
using System.Collections.Generic;
using Godot;
using Sinerys.Vision.Core.Pooling;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class EnemySpawner : Node3D
{
    private const int MaxQueuedSpawns = 64;

    [Export]
    public string EnemyScenePath { get; set; } = "res://Scenes/Enemies/Enemy.tscn";

    [Export]
    public Godot.Collections.Array<string> EnemyPool { get; set; } = new();

    [Export]
    public NodePath PlayerPath { get; set; } = new("../Player");

    [Export]
    public NodePath EntitiesParentPath { get; set; } = new("../Entities");

    [Export]
    public NodePath AnimatedSpritePath { get; set; } = new("AnimatedSprite3D");

    [Export(PropertyHint.Range, "1,200,1,or_greater")]
    public float SpawnRadius { get; set; } = 24.0f;

    [Export(PropertyHint.Range, "0,50,0.1,or_greater")]
    public float MinimumPlayerDistance { get; set; } = 12.0f;

    [Export(PropertyHint.Range, "0,10,0.05,or_greater")]
    public float SecondsBetweenSpawns { get; set; } = 0.25f;

    [Export(PropertyHint.Range, "0,256,1")]
    public int InitialEnemyPoolSize { get; set; } = 16;

    [Export(PropertyHint.Range, "1,10000,1")]
    public int MaximumPooledEnemies { get; set; } = 128;

    [Export(PropertyHint.Range, "1,256,1")]
    public int MaximumSpawnsPerFrame { get; set; } = 1;

    [Export(PropertyHint.Range, "1,10000,1")]
    public int FullSimulationEnemyLimit { get; set; } = 100;

    [Export(PropertyHint.Range, "1,8,1")]
    public int ReducedSimulationTickInterval { get; set; } = 4;

    private Node3D? _player;
    private Node3D? _entitiesParent;
    private PackedScene? _enemyScene;
    private ObjectPool<EnemyController>? _enemyPool;
    private readonly Dictionary<string, ObjectPool<EnemyController>> _typedEnemyPools =
        new(StringComparer.OrdinalIgnoreCase);
    private EnemyFactory? _enemyFactory;
    private SceneTree? _typedEnemyWarmupTree;
    private SceneTree? _enemySceneWarmupTree;
    private int _pendingSpawns;
    private float _spawnTimer;
    private bool _typedEnemyPoolReady;
    private int _typedEnemyPreloadIndex;
    private int _uniqueEnemyTypeCount = 1;

    public override void _Ready()
    {
        _player = GetNodeOrNull<Node3D>(PlayerPath);
        _entitiesParent = GetNodeOrNull<Node3D>(EntitiesParentPath);

        if (_player is null || _entitiesParent is null)
        {
            throw new InvalidOperationException(
                "EnemySpawner requires valid PlayerPath and EntitiesParentPath Node3D nodes.");
        }

        SpawnRadius = Mathf.Max(SpawnRadius, 0.0f);
        MinimumPlayerDistance = Mathf.Clamp(MinimumPlayerDistance, 0.0f, SpawnRadius);
        SecondsBetweenSpawns = Mathf.Max(SecondsBetweenSpawns, 0.0f);
        MaximumPooledEnemies = Math.Max(1, MaximumPooledEnemies);
        InitialEnemyPoolSize = Math.Clamp(InitialEnemyPoolSize, 0, MaximumPooledEnemies);
        MaximumSpawnsPerFrame = Math.Max(1, MaximumSpawnsPerFrame);
        FullSimulationEnemyLimit = Math.Max(1, FullSimulationEnemyLimit);
        ReducedSimulationTickInterval = Math.Clamp(ReducedSimulationTickInterval, 1, 8);

        if (EnemyPool.Count > 0)
        {
            _enemyFactory = new EnemyFactory();
            StartTypedEnemyWarmup();
        }
        else if (string.IsNullOrWhiteSpace(EnemyScenePath) ||
                 !ResourceLoader.Exists(EnemyScenePath, "PackedScene"))
        {
            throw new InvalidOperationException(
                $"Enemy scene does not exist or is not a PackedScene: '{EnemyScenePath}'.");
        }
        else
        {
            StartGenericEnemySceneWarmup();
        }
    }

    public int ActiveEnemyCount
    {
        get
        {
            int activeCount = _enemyPool?.ActiveCount ?? 0;
            foreach (ObjectPool<EnemyController> pool in _typedEnemyPools.Values)
                activeCount += pool.ActiveCount;
            return activeCount;
        }
    }

    public override void _ExitTree()
    {
        StopTypedEnemyWarmup();
        StopGenericEnemySceneWarmup();
        DespawnAll();
        _enemyPool?.ClearAvailable();
        foreach (ObjectPool<EnemyController> pool in _typedEnemyPools.Values)
            pool.ClearAvailable();
        _typedEnemyPools.Clear();
        _enemyPool = null;
        _enemyScene = null;
        _enemyFactory?.Dispose();
        _enemyFactory = null;
    }

    public override void _Process(double delta)
    {
        if (EnemyPool.Count > 0 && !_typedEnemyPoolReady)
            return;

        if (_pendingSpawns == 0)
        {
            return;
        }

        if (EnemyPool.Count == 0 && _enemyScene is null)
            return;

        _spawnTimer -= (float)delta;
        if (_spawnTimer > 0.0f)
        {
            return;
        }

        int spawnBudget = MaximumSpawnsPerFrame;
        while (_pendingSpawns > 0 && spawnBudget > 0 && _spawnTimer <= 0.0f)
        {
            SpawnOne();
            _pendingSpawns--;
            spawnBudget--;
            _spawnTimer = SecondsBetweenSpawns;
        }
    }

    public void RequestSpawn(int count = 1)
    {
        if (count <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Spawn count must be positive.");
        }

        if (_pendingSpawns > MaxQueuedSpawns - count)
        {
            throw new InvalidOperationException(
                $"EnemySpawner queue is limited to {MaxQueuedSpawns} pending enemies.");
        }

        _pendingSpawns += count;
    }

    private void StartGenericEnemySceneWarmup()
    {
        Error requestResult = ResourceLoader.LoadThreadedRequest(
            EnemyScenePath,
            "PackedScene",
            useSubThreads: true);
        if (requestResult != Error.Ok && requestResult != Error.Busy)
        {
            ReportLoadFailure($"Could not start threaded load (error: {requestResult}).");
            return;
        }

        SceneTree tree = GetTree();
        _enemySceneWarmupTree = tree;
        tree.ProcessFrame += PollEnemySceneLoad;
    }

    private void PollEnemySceneLoad()
    {
        SceneTree? tree = _enemySceneWarmupTree;
        if (tree is null)
            return;

        tree.ProcessFrame -= PollEnemySceneLoad;
        if (!IsInsideTree())
        {
            StopGenericEnemySceneWarmup();
            return;
        }

        ResourceLoader.ThreadLoadStatus status = ResourceLoader.LoadThreadedGetStatus(EnemyScenePath);
        if (status == ResourceLoader.ThreadLoadStatus.InProgress)
        {
            tree.ProcessFrame += PollEnemySceneLoad;
            return;
        }

        if (status != ResourceLoader.ThreadLoadStatus.Loaded)
        {
            ReportLoadFailure($"Threaded load failed (status: {status}).");
            _enemySceneWarmupTree = null;
            return;
        }

        _enemyScene = ResourceLoader.LoadThreadedGet(EnemyScenePath) as PackedScene;
        if (_enemyScene is null)
        {
            ReportLoadFailure("Loaded resource is not a PackedScene.");
            _enemySceneWarmupTree = null;
            return;
        }

        _enemySceneWarmupTree = null;
    }

    private void StopGenericEnemySceneWarmup()
    {
        if (_enemySceneWarmupTree is null)
            return;

        _enemySceneWarmupTree.ProcessFrame -= PollEnemySceneLoad;
        _enemySceneWarmupTree = null;
    }

    private void StartTypedEnemyWarmup()
    {
        _typedEnemyWarmupTree = GetTree();
        _typedEnemyWarmupTree.ProcessFrame += LoadTypedEnemyCatalog;
    }

    private void LoadTypedEnemyCatalog()
    {
        SceneTree? tree = _typedEnemyWarmupTree;
        if (tree is null)
            return;

        tree.ProcessFrame -= LoadTypedEnemyCatalog;
        if (!IsInsideTree())
        {
            StopTypedEnemyWarmup();
            return;
        }

        (_enemyFactory
            ?? throw new InvalidOperationException("Typed enemy factory is not initialized."))
            .LoadEnemyCatalog();
        tree.ProcessFrame += LoadTypedBossCatalog;
    }

    private void LoadTypedBossCatalog()
    {
        SceneTree? tree = _typedEnemyWarmupTree;
        if (tree is null)
            return;

        tree.ProcessFrame -= LoadTypedBossCatalog;
        if (!IsInsideTree())
        {
            StopTypedEnemyWarmup();
            return;
        }

        EnemyFactory factory = _enemyFactory
            ?? throw new InvalidOperationException("Typed enemy factory is not initialized.");
        factory.LoadBossCatalog();
        for (int index = 0; index < EnemyPool.Count; index++)
        {
            string enemyId = EnemyPool[index];
            if (string.IsNullOrWhiteSpace(enemyId))
                throw new InvalidOperationException("EnemyPool cannot contain an empty enemy id.");

            enemyId = enemyId.Trim();
            EnemyData? data = factory.GetData(enemyId);
            if (data is null)
                throw new InvalidOperationException($"EnemyPool contains unknown enemy id '{enemyId}'.");
            if (!ResourceLoader.Exists(data.ModelPath, "PackedScene"))
            {
                throw new InvalidOperationException(
                    $"Enemy '{enemyId}' has no valid PackedScene at '{data.ModelPath}'.");
            }

            EnemyPool[index] = enemyId;
        }

        _uniqueEnemyTypeCount = CountUniqueEnemyTypes();
        tree.ProcessFrame += PreloadTypedEnemyScene;
    }

    private void PreloadTypedEnemyScene()
    {
        SceneTree? tree = _typedEnemyWarmupTree;
        if (tree is null)
            return;

        tree.ProcessFrame -= PreloadTypedEnemyScene;
        if (!IsInsideTree())
        {
            StopTypedEnemyWarmup();
            return;
        }

        if (_typedEnemyPreloadIndex >= EnemyPool.Count)
        {
            _typedEnemyPoolReady = true;
            _typedEnemyWarmupTree = null;
            return;
        }

        string enemyId = EnemyPool[_typedEnemyPreloadIndex];
        EnemyFactory factory = _enemyFactory
            ?? throw new InvalidOperationException("Typed enemy factory is not initialized.");
        if (factory.TryPreload(enemyId))
            _typedEnemyPreloadIndex++;

        tree.ProcessFrame += PreloadTypedEnemyScene;
    }

    private void StopTypedEnemyWarmup()
    {
        if (_typedEnemyWarmupTree is null)
            return;

        _typedEnemyWarmupTree.ProcessFrame -= LoadTypedEnemyCatalog;
        _typedEnemyWarmupTree.ProcessFrame -= LoadTypedBossCatalog;
        _typedEnemyWarmupTree.ProcessFrame -= PreloadTypedEnemyScene;
        _typedEnemyWarmupTree = null;
    }

    private void SpawnOne()
    {
        if (_player is null ||
            _entitiesParent is null ||
            (EnemyPool.Count == 0 && _enemyScene is null))
        {
            throw new InvalidOperationException("EnemySpawner is not initialized.");
        }

        EnemyController enemy;
        if (EnemyPool.Count == 0)
        {
            _enemyPool ??= CreateEnemyPool();
            enemy = _enemyPool.Acquire();
        }
        else
        {
            string enemyId = EnemyPool[(int)GD.RandRange(0, EnemyPool.Count - 1)];
            enemy = GetOrCreateTypedEnemyPool(enemyId).Acquire();
        }

        enemy.GlobalPosition = GetSpawnPosition(_player.GlobalPosition);
    }

    public void DespawnAll()
    {
        _pendingSpawns = 0;
        _enemyPool?.ReleaseAll();
        foreach (ObjectPool<EnemyController> pool in _typedEnemyPools.Values)
            pool.ReleaseAll();
    }

    private ObjectPool<EnemyController> CreateEnemyPool()
    {
        if (_enemyScene is null || _entitiesParent is null)
            throw new InvalidOperationException("EnemySpawner cannot create a pool before scene loading completes.");

        return new ObjectPool<EnemyController>(
            CreatePooledEnemy,
            OnEnemyAcquired,
            OnEnemyReleased,
            InitialEnemyPoolSize,
            MaximumPooledEnemies);
    }

    private EnemyController CreatePooledEnemy()
    {
        if (_enemyScene is null || _entitiesParent is null)
            throw new InvalidOperationException("EnemySpawner is not initialized.");

        Node instance = _enemyScene.Instantiate();
        if (instance is not EnemyController enemy)
        {
            instance.QueueFree();
            throw new InvalidOperationException("Enemy scene root must use EnemyController.");
        }

        ConfigureEnemyVisuals(enemy);

        _entitiesParent.AddChild(enemy);
        return enemy;
    }

    private EnemyController CreatePooledEnemy(string enemyId)
    {
        if (_entitiesParent is null || _enemyFactory is null)
            throw new InvalidOperationException("EnemySpawner is not initialized for typed enemy creation.");

        EnemyController? enemy = _enemyFactory.Create(enemyId);
        if (enemy is null)
            throw new InvalidOperationException($"EnemyFactory could not create enemy '{enemyId}'.");

        ConfigureEnemyVisuals(enemy);
        _entitiesParent.AddChild(enemy);
        return enemy;
    }

    private ObjectPool<EnemyController> GetOrCreateTypedEnemyPool(string enemyId)
    {
        if (_typedEnemyPools.TryGetValue(enemyId, out ObjectPool<EnemyController>? existingPool))
            return existingPool;

        ObjectPool<EnemyController>? pool = null;
        pool = new ObjectPool<EnemyController>(
            () => CreatePooledEnemy(enemyId),
            enemy => OnEnemyAcquired(enemy, leasedEnemy => pool!.Release(leasedEnemy)),
            OnEnemyReleased,
            maxRetained: Math.Max(0, MaximumPooledEnemies / _uniqueEnemyTypeCount));
        _typedEnemyPools.Add(enemyId, pool);
        return pool;
    }

    private int CountUniqueEnemyTypes()
    {
        var uniqueTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string enemyId in EnemyPool)
            uniqueTypes.Add(enemyId);

        return Math.Max(1, uniqueTypes.Count);
    }

    private void ConfigureEnemyVisuals(EnemyController enemy)
    {
        if (AnimatedSpritePath.IsEmpty)
            return;

        AnimatedSprite3D? sprite = enemy.GetNodeOrNull<AnimatedSprite3D>(AnimatedSpritePath);
        if (sprite is null)
        {
            enemy.QueueFree();
            throw new InvalidOperationException(
                $"Enemy scene must contain an AnimatedSprite3D at '{AnimatedSpritePath}'.");
        }

        sprite.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
    }

    private void OnEnemyAcquired(EnemyController enemy)
    {
        OnEnemyAcquired(enemy, ReturnEnemyToPool);
    }

    private void OnEnemyAcquired(
        EnemyController enemy,
        Action<EnemyController> returnToPool)
    {
        enemy.SetPoolActive(true);
        enemy.ResetForPool();
        int interval = ActiveEnemyCount > FullSimulationEnemyLimit
            ? ReducedSimulationTickInterval
            : 1;
        enemy.SetSimulationTickInterval(interval);
        enemy.PoolReturnHandler = returnToPool;
    }

    private void OnEnemyReleased(EnemyController enemy)
    {
        enemy.PoolReturnHandler = null;
        enemy.ResetForPool();
        enemy.SetSimulationTickInterval(1);
        enemy.SetPoolActive(false);
    }

    private void ReturnEnemyToPool(EnemyController enemy)
    {
        _enemyPool?.Release(enemy);
    }

    private Vector3 GetSpawnPosition(Vector3 playerPosition)
    {
        float safeSpawnRadius = Mathf.Max(0.0f, SpawnRadius);
        float safeMinimumDistance = Mathf.Clamp(MinimumPlayerDistance, 0.0f, safeSpawnRadius);
        float minimumDistanceSquared = safeMinimumDistance * safeMinimumDistance;
        float maxDistanceSquared = MathF.Max(0.0f, safeSpawnRadius * safeSpawnRadius - minimumDistanceSquared);
        float angle = GD.Randf() * Mathf.Tau;
        float radius = Mathf.Sqrt(
            GD.Randf() * maxDistanceSquared + minimumDistanceSquared);

        return playerPosition + new Vector3(
            Mathf.Cos(angle) * radius,
            0.0f,
            Mathf.Sin(angle) * radius);
    }

    private void ReportLoadFailure(string reason)
    {
        GD.PushError($"EnemySpawner: {reason} Scene: '{EnemyScenePath}'.");
        _pendingSpawns = 0;
        _enemyScene = null;
        _spawnTimer = 0.0f;
    }
}
