using System;
using System.Collections.Generic;
using Godot;
using ConquerOfDarkness;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace Sinerys.Vision.Modes.Horde;

public partial class HordeModeController : Node3D
{
    public const int MaximumWave = 25;
    public const int MaximumConcurrentEnemies = 64;
    public const int MaximumSpawnsPerFrame = 4;
    private const int PlayerLimit = 16;
    private const string BossEnemyId = "elite_enforcer";

    private static readonly Vector3[] AttackFronts =
    {
        new(-42.0f, 0.0f, 0.0f),
        new(42.0f, 0.0f, 0.0f),
        new(0.0f, 0.0f, -42.0f),
        new(0.0f, 0.0f, 42.0f)
    };

    private static readonly string[] EnemyRotation =
    {
        "predator_basic",
        "spore_crawler",
        "predator_hunter",
        "rift_stalker",
        "rift_brute",
        "elite_enforcer"
    };

    private readonly List<EnemyController> _activeEnemies = new();
    private readonly List<Node3D> _defenses = new();
    private EnemyFactory? _enemyFactory;
    private Node3D? _enemiesRoot;
    private int _pendingEnemies;
    private int _spawnedInWave;
    private int _waveEnemyCount;
    private int _nextFront;
    private bool _spawningEnabled;

    [Signal]
    public delegate void WaveStartedEventHandler(int wave, int enemyCount, int difficulty);

    [Signal]
    public delegate void WaveProgressEventHandler(int wave, int spawned, int total, int active);

    [Signal]
    public delegate void WaveCompletedEventHandler(int wave);

    [Signal]
    public delegate void BossSpawnedEventHandler(int wave, string enemyId);

    [Signal]
    public delegate void MutagenUnlockedEventHandler(string mutagenId, int wave);

    [Signal]
    public delegate void DefenseDeployedEventHandler(string defenseType, Vector3 position);

    [Signal]
    public delegate void ExtractionOpenedEventHandler();

    public int CurrentWave { get; private set; }
    public int CurrentWaveEnemyCount => _waveEnemyCount;
    public int PendingEnemyCount => _pendingEnemies;
    public int ActiveEnemyCount => _activeEnemies.Count;
    public int SpawnedEnemyCount => _spawnedInWave;
    public int Difficulty => Mathf.Max(1, CurrentWave);
    public int AttackFrontCount => AttackFronts.Length;
    public int DeployedDefenseCount => _defenses.Count;
    public bool IsWaveInProgress => CurrentWave > 0 &&
        (_pendingEnemies > 0 || _activeEnemies.Count > 0);

    public override void _Ready()
    {
        BuildCampGeometry();
        _enemiesRoot = new Node3D { Name = "Enemies" };
        AddChild(_enemiesRoot);
        _enemyFactory = new EnemyFactory();
        _enemyFactory.LoadCatalog();
        ValidateEnemyProfiles();
    }

    public override void _ExitTree()
    {
        _spawningEnabled = false;
        foreach (EnemyController enemy in _activeEnemies)
        {
            if (GodotObject.IsInstanceValid(enemy))
                enemy.Destroyed -= OnEnemyDestroyed;
        }
        _activeEnemies.Clear();
        _enemyFactory?.Dispose();
        _enemyFactory = null;
    }

    public static int GetEnemyCountForWave(int wave)
    {
        if (wave <= 0)
            throw new ArgumentOutOfRangeException(nameof(wave));
        if (wave <= 5)
            return 100;
        if (wave <= 10)
            return 500;
        if (wave <= 15)
            return 1000;
        if (wave <= 20)
            return 5000;
        return 10000;
    }

    public static int GetDifficultyForWave(int wave)
    {
        if (wave <= 0)
            throw new ArgumentOutOfRangeException(nameof(wave));
        return wave;
    }

    public Vector3 GetAttackFront(int frontIndex)
    {
        if (frontIndex < 0 || frontIndex >= AttackFronts.Length)
            throw new ArgumentOutOfRangeException(nameof(frontIndex));
        return AttackFronts[frontIndex];
    }

    public bool StartNextWave()
    {
        if (_enemyFactory is null || _enemiesRoot is null)
            throw new InvalidOperationException("Horde mode has not finished initializing.");
        if (IsWaveInProgress)
            return false;
        if (CurrentWave >= MaximumWave)
        {
            EmitSignal(SignalName.ExtractionOpened);
            return false;
        }

        CurrentWave++;
        _waveEnemyCount = GetEnemyCountForWave(CurrentWave);
        _pendingEnemies = _waveEnemyCount;
        _spawnedInWave = 0;
        _spawningEnabled = true;
        EmitSignal(SignalName.WaveStarted, CurrentWave, _waveEnemyCount, Difficulty);

        if (CurrentWave == MaximumWave)
            EmitSignal(SignalName.BossSpawned, CurrentWave, BossEnemyId);
        UnlockMutagensForWave(CurrentWave);
        SpawnWithinBudget();
        return true;
    }

    public bool DeployDefense(string defenseType, Vector3 position)
    {
        if (string.IsNullOrWhiteSpace(defenseType))
            throw new ArgumentException("Defense type cannot be empty.", nameof(defenseType));
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
            throw new ArgumentOutOfRangeException(nameof(position));

        switch (defenseType)
        {
            case "barricade":
                AddBarricade(position);
                break;
            case "mine":
                AddMine(position);
                break;
            case "turret":
                AddTurret(position);
                break;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(defenseType), defenseType, "Supported defenses are barricade, mine, and turret.");
        }

        EmitSignal(SignalName.DefenseDeployed, defenseType, position);
        return true;
    }

    private void BuildCampGeometry()
    {
        var ground = new StaticBody3D { Name = "CampGround" };
        ground.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(120.0f, 1.0f, 120.0f) },
            Position = new Vector3(0.0f, -0.5f, 0.0f)
        });
        AddChild(ground);

        AddBox("FortifiedCamp", new Vector3(0.0f, 1.0f, 0.0f),
            new Vector3(18.0f, 2.0f, 18.0f), new Color(0.26f, 0.32f, 0.34f), true);
        AddBox("ExtractionPoint", new Vector3(0.0f, 0.1f, 10.0f),
            new Vector3(6.0f, 0.2f, 4.0f), Colors.Cyan, false);
        AddPerimeterTurrets();
        BuildAttackFrontGeometry();
        BuildEscapeZiplineGeometry();
        BuildCampPointLineGeometry();
    }

    private void AddPerimeterTurrets()
    {
        for (int index = 0; index < 8; index++)
        {
            float angle = Mathf.Tau * index / 8.0f;
            Vector3 position = new(Mathf.Cos(angle) * 15.0f, 1.5f, Mathf.Sin(angle) * 15.0f);
            AddTurret(position);
        }
    }

    private void BuildAttackFrontGeometry()
    {
        for (int index = 0; index < AttackFronts.Length; index++)
        {
            Vector3 front = AttackFronts[index];
            var marker = new MeshInstance3D
            {
                Name = $"AttackFront{index + 1}",
                Position = front + new Vector3(0.0f, 0.4f, 0.0f),
                Mesh = new SphereMesh { Radius = 0.7f, Height = 1.4f },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = new Color(0.72f, 0.12f, 0.10f),
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
                }
            };
            AddChild(marker);
        }
    }

    private void BuildEscapeZiplineGeometry()
    {
        Vector3 camp = new(0.0f, 1.0f, 0.0f);
        foreach (Vector3 front in AttackFronts)
        {
            Vector3 escape = front * 1.1f + new Vector3(0.0f, 8.0f, 0.0f);
            AddMarker("ZiplineAnchor", escape, Colors.Cyan);
            AddSimpleLine("EscapeZipline", camp, escape, Colors.Cyan, 0.05f);
        }
    }

    private void BuildCampPointLineGeometry()
    {
        var points = new List<PointInstanceData>(16);
        var lines = new List<LineInstanceData>(12);
        points.Add(new PointInstanceData(Vector3.Zero, Colors.Gold, 2.0f));
        for (int index = 0; index < AttackFronts.Length; index++)
        {
            Vector3 front = AttackFronts[index];
            points.Add(new PointInstanceData(front, new Color(0.85f, 0.2f, 0.15f), 1.0f));
            lines.Add(new LineInstanceData(0, index + 1, Colors.OrangeRed, 0.15f));

            Vector3 zipline = front * 1.1f + new Vector3(0.0f, 8.0f, 0.0f);
            points.Add(new PointInstanceData(zipline, Colors.Cyan, 0.45f));
            lines.Add(new LineInstanceData(0, index + 5, Colors.Cyan, 0.04f));
        }

        var pointRenderer = new PointCloudRenderer { Name = "CampPoints", MaximumInstances = 32 };
        pointRenderer.SetPoints(points);
        AddChild(pointRenderer);
        var lineRenderer = new LineChainRenderer { Name = "CampLines", MaximumInstances = 32 };
        lineRenderer.SetGeometry(points, lines);
        AddChild(lineRenderer);
    }

    private void AddBarricade(Vector3 position)
    {
        var body = new StaticBody3D { Name = $"Barricade{_defenses.Count}" };
        body.Position = position;
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(3.0f, 1.5f, 0.5f) }
        });
        AddChild(body);
        AddDefenseMesh(body.Name, position, new Vector3(3.0f, 1.5f, 0.5f), new Color(0.44f, 0.31f, 0.18f));
        _defenses.Add(body);
    }

    private void AddMine(Vector3 position)
    {
        var mine = new Area3D { Name = $"Mine{_defenses.Count}", Position = position };
        mine.AddChild(new CollisionShape3D
        {
            Shape = new SphereShape3D { Radius = 2.0f }
        });
        AddChild(mine);
        AddDefenseMesh(mine.Name, position, new Vector3(0.35f, 0.12f, 0.35f), Colors.OrangeRed);
        _defenses.Add(mine);
    }

    private void AddTurret(Vector3 position)
    {
        var turret = new Node3D { Name = $"Turret{_defenses.Count}", Position = position };
        var mesh = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.45f, BottomRadius = 0.65f, Height = 1.5f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.48f, 0.5f) }
        };
        turret.AddChild(mesh);
        AddChild(turret);
        _defenses.Add(turret);
    }

    private void AddDefenseMesh(string name, Vector3 position, Vector3 size, Color color)
    {
        AddChild(new MeshInstance3D
        {
            Name = $"{name}Visual",
            Position = position + new Vector3(0.0f, size.Y * 0.5f, 0.0f),
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color }
        });
    }

    private void AddBox(string name, Vector3 position, Vector3 size, Color color, bool collision)
    {
        var mesh = new MeshInstance3D
        {
            Name = name,
            Position = position,
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.9f }
        };
        AddChild(mesh);
        if (!collision)
            return;

        var body = new StaticBody3D { Name = $"{name}Collision", Position = position };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
    }

    private void AddMarker(string name, Vector3 position, Color color)
    {
        AddChild(new MeshInstance3D
        {
            Name = $"{name}{_defenses.Count}",
            Position = position,
            Mesh = new SphereMesh { Radius = 0.25f, Height = 0.5f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = color,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }
        });
    }

    private void AddSimpleLine(string name, Vector3 from, Vector3 to, Color color, float thickness)
    {
        var line = new MeshInstance3D { Name = name };
        var points = new[]
        {
            new PointInstanceData(from, color, 0.1f),
            new PointInstanceData(to, color, 0.1f)
        };
        var renderer = new LineChainRenderer { MaximumInstances = 1 };
        renderer.SetGeometry(points, new[] { new LineInstanceData(0, 1, color, thickness) });
        line.AddChild(renderer);
        AddChild(line);
    }

    private void SpawnWithinBudget()
    {
        if (!_spawningEnabled || _enemyFactory is null || _enemiesRoot is null)
            return;

        int spawnBudget = MaximumSpawnsPerFrame;
        while (_pendingEnemies > 0 &&
            _activeEnemies.Count < MaximumConcurrentEnemies &&
            spawnBudget-- > 0)
        {
            string enemyId = GetEnemyIdForSpawn(_spawnedInWave);
            EnemyController? enemy = _enemyFactory.Create(enemyId);
            if (enemy is null)
                throw new InvalidOperationException($"EnemyFactory failed to create '{enemyId}'.");

            int frontIndex = _nextFront;
            _nextFront = (_nextFront + 1) % AttackFronts.Length;
            Vector3 offset = GetSpawnOffset(_spawnedInWave);
            enemy.Position = AttackFronts[frontIndex] + offset;
            enemy.Destroyed += OnEnemyDestroyed;
            _enemiesRoot.AddChild(enemy);
            _activeEnemies.Add(enemy);
            _pendingEnemies--;
            _spawnedInWave++;
        }

        EmitSignal(SignalName.WaveProgress, CurrentWave, _spawnedInWave, _waveEnemyCount, _activeEnemies.Count);
        if (_pendingEnemies == 0 && _activeEnemies.Count == 0)
            CompleteCurrentWave();
    }

    private void OnEnemyDestroyed()
    {
        if (!_spawningEnabled)
            return;

        for (int index = _activeEnemies.Count - 1; index >= 0; index--)
        {
            EnemyController enemy = _activeEnemies[index];
            if (GodotObject.IsInstanceValid(enemy) && enemy.CurrentHealth <= 0.0f)
            {
                enemy.Destroyed -= OnEnemyDestroyed;
                _activeEnemies.RemoveAt(index);
                break;
            }
        }

        CallDeferred(nameof(SpawnWithinBudget));
    }

    private void CompleteCurrentWave()
    {
        if (!_spawningEnabled)
            return;
        _spawningEnabled = false;
        EmitSignal(SignalName.WaveCompleted, CurrentWave);
        if (CurrentWave == MaximumWave)
            EmitSignal(SignalName.ExtractionOpened);
    }

    private void UnlockMutagensForWave(int wave)
    {
        string? mutagen = wave switch
        {
            3 => "strength",
            6 => "speed",
            9 => "perception",
            12 => "regeneration",
            15 => "anomaly",
            _ => null
        };
        if (mutagen is not null)
            EmitSignal(SignalName.MutagenUnlocked, mutagen, wave);
    }

    private string GetEnemyIdForSpawn(int spawnIndex)
    {
        if (CurrentWave == MaximumWave && spawnIndex == 0)
            return BossEnemyId;
        int enemyIndex = (CurrentWave - 1 + spawnIndex) % EnemyRotation.Length;
        return EnemyRotation[enemyIndex];
    }

    private static Vector3 GetSpawnOffset(int spawnIndex)
    {
        int ringIndex = spawnIndex % 16;
        float angle = Mathf.Tau * ringIndex / 16.0f;
        float radius = 2.5f + (spawnIndex / 16 % 3) * 1.5f;
        return new Vector3(Mathf.Cos(angle) * radius, 0.0f, Mathf.Sin(angle) * radius);
    }

    private void ValidateEnemyProfiles()
    {
        foreach (string enemyId in EnemyRotation)
        {
            if (_enemyFactory?.GetData(enemyId) is null)
                throw new InvalidOperationException($"Horde mode requires enemy profile '{enemyId}'.");
        }
    }
}
