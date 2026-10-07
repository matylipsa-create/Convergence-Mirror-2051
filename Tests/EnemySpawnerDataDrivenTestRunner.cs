using Godot;

namespace ConquerOfDarkness;

public partial class EnemySpawnerDataDrivenTestRunner : Node
{
    private int _failures;
    private int _waitFrames;
    private bool _completed;
    private Node3D? _typedEntities;
    private Node3D? _defaultEntities;
    private EnemySpawner? _typedSpawner;
    private EnemySpawner? _defaultSpawner;
    private Node3D? _player;

    public override void _Ready()
    {
        _player = new Node3D { Name = "Player" };
        _player.AddToGroup("Player");
        AddChild(_player);

        _typedEntities = new Node3D { Name = "TypedEntities" };
        AddChild(_typedEntities);
        _defaultEntities = new Node3D { Name = "DefaultEntities" };
        AddChild(_defaultEntities);

        _typedSpawner = new EnemySpawner
        {
            Name = "TypedSpawner",
            PlayerPath = "../Player",
            EntitiesParentPath = "../TypedEntities",
            EnemyPool = new Godot.Collections.Array<string> { "wolf" },
            InitialEnemyPoolSize = 0,
            MaximumPooledEnemies = 8,
            SpawnRadius = 0.0f,
            MinimumPlayerDistance = 0.0f,
            SecondsBetweenSpawns = 0.0f
        };
        AddChild(_typedSpawner);

        _defaultSpawner = new EnemySpawner
        {
            Name = "DefaultSpawner",
            PlayerPath = "../Player",
            EntitiesParentPath = "../DefaultEntities",
            InitialEnemyPoolSize = 0,
            MaximumPooledEnemies = 8,
            SpawnRadius = 0.0f,
            MinimumPlayerDistance = 0.0f,
            SecondsBetweenSpawns = 0.0f
        };
        AddChild(_defaultSpawner);

        _typedSpawner.RequestSpawn();
        _defaultSpawner.RequestSpawn();
    }

    public override void _Process(double delta)
    {
        if (_completed)
        {
            GetTree().Quit(_failures == 0 ? 0 : 1);
            return;
        }

        if (_typedSpawner is null || _defaultSpawner is null ||
            _typedEntities is null || _defaultEntities is null)
        {
            return;
        }

        _waitFrames++;
        if ((_typedSpawner.ActiveEnemyCount == 0 || _defaultSpawner.ActiveEnemyCount == 0) &&
            _waitFrames < 240)
        {
            return;
        }

        Assert(_typedSpawner.ActiveEnemyCount == 1, "The typed spawner did not lease one enemy.");
        Assert(_defaultSpawner.ActiveEnemyCount == 1, "The default spawner did not lease one enemy.");
        EnemyController? typedEnemy = FindEnemy(_typedEntities);
        EnemyController? defaultEnemy = FindEnemy(_defaultEntities);
        Assert(typedEnemy?.GetEnemyId() == "wolf", "The configured pool did not spawn its selected type.");
        Assert(defaultEnemy?.GetEnemyId() == "default",
            "The empty type pool no longer spawns the original generic enemy.");
        Assert(
            typedEnemy?.GetNodeOrNull<PredatorBehaviorController>("PredatorBehaviorController") is not null,
            "The typed spawner did not preserve the configured predator behavior.");

        _typedSpawner.DespawnAll();
        _defaultSpawner.DespawnAll();
        Assert(_typedSpawner.ActiveEnemyCount == 0, "Typed despawn did not release the pooled enemy.");
        Assert(_defaultSpawner.ActiveEnemyCount == 0, "Default despawn did not release the pooled enemy.");

        GD.Print($"Data-driven enemy spawner tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases=7.");
        _completed = true;
        _typedSpawner.Free();
        _defaultSpawner.Free();
        _typedEntities.Free();
        _defaultEntities.Free();
        _player?.Free();
        _typedSpawner = null;
        _defaultSpawner = null;
        _typedEntities = null;
        _defaultEntities = null;
        _player = null;
    }

    private static EnemyController? FindEnemy(Node3D parent)
    {
        return parent.GetChildCount() > 0
            ? parent.GetChild(0) as EnemyController
            : null;
    }

    private void Assert(bool condition, string message)
    {
        if (!condition)
        {
            _failures++;
            GD.PushError(message);
        }
    }
}
