using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class EnemySpawner : Node3D
{
    private const int MaxQueuedSpawns = 64;

    [Export]
    public string EnemyScenePath { get; set; } = "res://Scenes/Enemies/Enemy.tscn";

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

    private Node3D? _player;
    private Node3D? _entitiesParent;
    private PackedScene? _enemyScene;
    private int _pendingSpawns;
    private float _spawnTimer;
    private bool _loadRequested;

    public override void _Ready()
    {
        if (string.IsNullOrWhiteSpace(EnemyScenePath) ||
            !ResourceLoader.Exists(EnemyScenePath, "PackedScene"))
        {
            throw new InvalidOperationException(
                $"Enemy scene does not exist or is not a PackedScene: '{EnemyScenePath}'.");
        }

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
    }

    public override void _Process(double delta)
    {
        if (_pendingSpawns == 0)
        {
            return;
        }

        if (_enemyScene is null && !PollEnemySceneLoad())
        {
            return;
        }

        _spawnTimer -= (float)delta;
        if (_spawnTimer > 0.0f)
        {
            return;
        }

        SpawnOne();
        _pendingSpawns--;
        _spawnTimer = SecondsBetweenSpawns;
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

    private bool PollEnemySceneLoad()
    {
        if (!_loadRequested)
        {
            Error requestResult = ResourceLoader.LoadThreadedRequest(
                EnemyScenePath, "PackedScene", useSubThreads: true);

            if (requestResult != Error.Ok)
            {
                ReportLoadFailure($"Could not start threaded load (error: {requestResult}).");
                return false;
            }

            _loadRequested = true;
            return false;
        }

        ResourceLoader.ThreadLoadStatus status =
            ResourceLoader.LoadThreadedGetStatus(EnemyScenePath);

        if (status == ResourceLoader.ThreadLoadStatus.InProgress)
        {
            return false;
        }

        if (status != ResourceLoader.ThreadLoadStatus.Loaded)
        {
            ReportLoadFailure($"Threaded load failed (status: {status}).");
            return false;
        }

        _enemyScene = ResourceLoader.LoadThreadedGet(EnemyScenePath) as PackedScene;
        if (_enemyScene is null)
        {
            ReportLoadFailure("Loaded resource is not a PackedScene.");
            return false;
        }

        _loadRequested = false;
        return true;
    }

    private void SpawnOne()
    {
        if (_player is null || _entitiesParent is null || _enemyScene is null)
        {
            throw new InvalidOperationException("EnemySpawner is not initialized.");
        }

        Node instance = _enemyScene.Instantiate();
        if (instance is not Node3D enemy)
        {
            instance.QueueFree();
            throw new InvalidOperationException("Enemy scene root must inherit Node3D.");
        }

        if (!AnimatedSpritePath.IsEmpty)
        {
            AnimatedSprite3D? sprite = enemy.GetNodeOrNull<AnimatedSprite3D>(AnimatedSpritePath);
            if (sprite is null)
            {
                enemy.QueueFree();
                throw new InvalidOperationException(
                    $"Enemy scene must contain an AnimatedSprite3D at '{AnimatedSpritePath}'.");
            }

            sprite.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        }

        _entitiesParent.AddChild(enemy);
        enemy.GlobalPosition = GetSpawnPosition(_player.GlobalPosition);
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
        _loadRequested = false;
        _enemyScene = null;
        _spawnTimer = 0.0f;
    }
}
