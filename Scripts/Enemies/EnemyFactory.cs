using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Convergence.Binders;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace ConquerOfDarkness;

public sealed class EnemyFactory : IDisposable
{
    private const string DefaultCatalogPath = "res://Data/Enemies/enemy_types.json";
    private const string BossCatalogPath = "res://Data/Bosses/boss_roster.json";
    private const int MaximumIkSegments = 10;
    private const int MaximumIkChains = 8;

    private readonly string _catalogPath;
    private readonly Dictionary<string, EnemyData> _catalog =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PackedScene> _sceneCache =
        new(StringComparer.Ordinal);
    private bool _isLoaded;
    private bool _isDisposed;

    public EnemyFactory(string catalogPath = DefaultCatalogPath)
    {
        if (string.IsNullOrWhiteSpace(catalogPath))
            throw new ArgumentException("Catalog path cannot be empty.", nameof(catalogPath));

        _catalogPath = catalogPath;
    }

    public int LoadedCount => _catalog.Count;

    public IReadOnlyCollection<string> EnemyIds
    {
        get
        {
            LoadCatalog();
            return _catalog.Keys;
        }
    }

    public int LoadCatalog()
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        if (_isLoaded)
            return _catalog.Count;

        if (!GodotFileAccess.FileExists(_catalogPath))
            throw new FileNotFoundException($"Enemy catalog was not found: '{_catalogPath}'.");

        string json = GodotFileAccess.GetFileAsString(_catalogPath);
        if (!JsonSynapseAgent.TryValidateContentJson(json, out string contentError))
            throw new InvalidDataException($"Enemy catalog '{_catalogPath}' is invalid: {contentError}.");
        EnemyCatalogDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<EnemyCatalogDocument>(
                json,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"Enemy catalog '{_catalogPath}' contains invalid JSON.", exception);
        }

        if (document?.EnemyTypes is null || document.EnemyTypes.Count == 0)
            throw new InvalidDataException($"Enemy catalog '{_catalogPath}' has no enemyTypes entries.");

        var parsedCatalog = new Dictionary<string, EnemyData>(StringComparer.OrdinalIgnoreCase);
        foreach (EnemyData? data in document.EnemyTypes)
        {
            if (data is null || string.IsNullOrWhiteSpace(data.Id))
                throw new InvalidDataException("Every enemy catalog entry must have a non-empty id.");
            if (data.Health <= 0 || data.Damage < 0 ||
                !float.IsFinite(data.Speed) || data.Speed <= 0.0f)
            {
                throw new InvalidDataException(
                    $"Enemy '{data.Id}' has invalid health, damage, or speed values.");
            }
            if (string.IsNullOrWhiteSpace(data.ModelPath))
                throw new InvalidDataException($"Enemy '{data.Id}' has an empty modelPath.");

            if (!parsedCatalog.TryAdd(data.Id, data))
                throw new InvalidDataException($"Enemy catalog contains duplicate id '{data.Id}'.");
        }

        if (!GodotFileAccess.FileExists(BossCatalogPath))
            throw new FileNotFoundException($"Boss catalog was not found: '{BossCatalogPath}'.");

        string bossJson = GodotFileAccess.GetFileAsString(BossCatalogPath);
        if (!JsonSynapseAgent.TryValidateContentJson(bossJson, out string bossContentError))
            throw new InvalidDataException($"Boss catalog '{BossCatalogPath}' is invalid: {bossContentError}.");
        BossCatalogDocument? bossDocument;
        try
        {
            bossDocument = JsonSerializer.Deserialize<BossCatalogDocument>(
                bossJson,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"Boss catalog '{BossCatalogPath}' contains invalid JSON.", exception);
        }

        if (bossDocument?.BossTypes is null || bossDocument.BossTypes.Count != 7)
            throw new InvalidDataException(
                $"Boss catalog '{BossCatalogPath}' must contain exactly seven bosses.");

        foreach (BossDefinition boss in bossDocument.BossTypes)
        {
            if (string.IsNullOrWhiteSpace(boss.Id) ||
                string.IsNullOrWhiteSpace(boss.Name) ||
                boss.Health <= 0 ||
                boss.Damage < 0 ||
                !float.IsFinite(boss.Speed) ||
                boss.Speed <= 0.0f ||
                string.IsNullOrWhiteSpace(boss.ModelPath) ||
                !IsValidHexColor(boss.ColorHex))
            {
                throw new InvalidDataException(
                    $"Boss '{boss.Id}' has invalid identity, stats, color, or model path.");
            }

            var bossEnemy = new EnemyData
            {
                Id = boss.Id,
                Name = boss.Name,
                Health = boss.Health,
                Damage = boss.Damage,
                Speed = boss.Speed,
                MovementProfile = boss.MovementProfile,
                Behavior = boss.Behavior,
                BossMechanic = boss.Mechanic,
                Weakness = boss.Weakness,
                WeakPoint = boss.WeakPoint,
                Blood = boss.ColorHex,
                ModelPath = boss.ModelPath,
                Role = "boss"
            };
            if (!parsedCatalog.TryAdd(bossEnemy.Id, bossEnemy))
                throw new InvalidDataException($"Boss catalog contains duplicate id '{bossEnemy.Id}'.");
        }

        foreach ((string id, EnemyData data) in parsedCatalog)
            _catalog.Add(id, data);

        _isLoaded = true;
        GD.Print($"[EnemyFactory] Loaded {_catalog.Count} enemy profiles.");
        return _catalog.Count;
    }

    private static bool IsValidHexColor(string value) =>
        value.Length == 7 &&
        value[0] == '#' &&
        byte.TryParse(value.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out _) &&
        byte.TryParse(value.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out _) &&
        byte.TryParse(value.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out _);

    public EnemyData? GetData(string enemyId)
    {
        if (string.IsNullOrWhiteSpace(enemyId))
            throw new ArgumentException("Enemy id cannot be empty.", nameof(enemyId));

        LoadCatalog();
        return _catalog.TryGetValue(enemyId, out EnemyData? data) ? data : null;
    }

    public void Preload(string enemyId)
    {
        EnemyData data = GetData(enemyId)
            ?? throw new KeyNotFoundException($"Enemy profile '{enemyId}' is not present in the catalog.");
        if (_sceneCache.ContainsKey(data.ModelPath))
            return;

        PackedScene scene = ResourceLoader.Load<PackedScene>(data.ModelPath)
            ?? throw new InvalidDataException(
                $"Enemy scene for '{data.Id}' could not be loaded from '{data.ModelPath}'.");
        _sceneCache.Add(data.ModelPath, scene);
    }

    public EnemyController? Create(string enemyId)
    {
        EnemyData? data = GetData(enemyId);
        if (data is null)
        {
            GD.PushWarning($"[EnemyFactory] Unknown enemy id '{enemyId}'.");
            return null;
        }

        return Create(data);
    }

    public EnemyController? Create(EnemyData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (string.IsNullOrWhiteSpace(data.Id) ||
            data.Health <= 0 ||
            data.Damage < 0 ||
            !float.IsFinite(data.Speed) ||
            data.Speed <= 0.0f ||
            string.IsNullOrWhiteSpace(data.ModelPath))
        {
            throw new ArgumentException("Enemy profile contains invalid identity, stats, or model path.", nameof(data));
        }

        if (!_sceneCache.TryGetValue(data.ModelPath, out PackedScene? scene))
        {
            scene = ResourceLoader.Load<PackedScene>(data.ModelPath);
            if (scene is null)
            {
                GD.PushError(
                    $"[EnemyFactory] Enemy '{data.Id}' scene could not be loaded: '{data.ModelPath}'.");
                return null;
            }

            _sceneCache.Add(data.ModelPath, scene);
        }

        Node instance = scene.Instantiate();
        if (instance is not EnemyController enemy)
        {
            instance.QueueFree();
            GD.PushError(
                $"[EnemyFactory] Scene '{data.ModelPath}' for '{data.Id}' must have an EnemyController root.");
            return null;
        }

        enemy.Configure(data);
        enemy.Name = data.Id;
        if (!string.IsNullOrWhiteSpace(data.Name))
            enemy.SetMeta("DisplayName", data.Name);
        if (!string.IsNullOrWhiteSpace(data.Blood))
            enemy.SetMeta("BloodColor", data.Blood);
        if (!string.IsNullOrWhiteSpace(data.WeakPoint))
            enemy.SetMeta("WeakPoint", data.WeakPoint);
        if (!string.IsNullOrWhiteSpace(data.BossMechanic))
            enemy.SetMeta("BossMechanic", data.BossMechanic);
        var memory = new MemoryComponent { Name = "MemoryComponent" };
        if (!string.IsNullOrWhiteSpace(data.MovementProfile))
        {
            EnemyStudyCatalog.TryGet(data.MovementProfile, out EnemyStudyProfile? studyProfile);
            memory.ConfigureStudy(studyProfile);
        }
        else
        {
            memory.ConfigureStudy(null);
        }
        enemy.AddChild(memory);
        if (!string.IsNullOrWhiteSpace(data.MovementProfile))
        {
            enemy.AddChild(new MovementComponent { Name = "MovementComponent" });
            enemy.GetNode<MovementComponent>("MovementComponent")
                .SetProfile(MovementProfileCatalog.Get(data.MovementProfile));
        }
        ConfigureIk(enemy, data.IK);
        ConfigureBehavior(enemy, data);
        return enemy;
    }

    public void Dispose()
    {
        if (_isDisposed)
            return;

        _sceneCache.Clear();
        _catalog.Clear();
        _isLoaded = false;
        _isDisposed = true;
    }

    private static void ConfigureIk(EnemyController enemy, IKSettings? settings)
    {
        if (settings?.Enabled != true)
            return;

        int segmentCount = Mathf.Clamp(settings.Segments, 3, MaximumIkSegments);
        int chainCount = Mathf.Clamp(settings.ChainCount, 1, MaximumIkChains);
        float segmentLength = float.IsFinite(settings.SegmentLength)
            ? Mathf.Max(0.05f, settings.SegmentLength)
            : 0.5f;

        for (int index = 0; index < chainCount; index++)
        {
            enemy.AddChild(new IKChain
            {
                Name = $"{settings.ChainType}_{index}",
                SegmentCount = segmentCount,
                SegmentLength = segmentLength
            });
        }
    }

    private static void ConfigureBehavior(EnemyController enemy, EnemyData data)
    {
        PredatorTier? tier = data.Behavior switch
        {
            "pack_flank" or "pack_flank_howl" or "breeder_swarm" => PredatorTier.Wolf,
            "ambush" or "ambush_retreat" or "reaper_hunt" or "nigredo_mirror" =>
                data.Id.Equals("tiger", StringComparison.OrdinalIgnoreCase) ||
                data.Behavior is "reaper_hunt" or "nigredo_mirror"
                    ? PredatorTier.Tiger
                    : null,
            "test_patterns" or "test_patterns_burst" or "nightmare_burst" or "chaos_burst" =>
                PredatorTier.Raptor,
            "prioritize_wounded" or "omnios_gravity" or "aegis_phases" => PredatorTier.Hyena,
            _ => null
        };

        if (tier is not { } predatorTier)
            return;

        var behavior = new PredatorBehaviorController
        {
            Name = "PredatorBehaviorController",
            BehaviorTier = predatorTier.ToString(),
            BaseMovementSpeed = data.Speed,
            PackSize = Mathf.Clamp(data.PackSize, 1, 8),
            BurstCount = Mathf.Clamp(data.BurstCount, 1, 10),
            BurstIntervalSeconds = Mathf.Clamp(data.BurstIntervalSeconds, 0.02f, 1.0f),
            TigerMinimumAttackIntervalSeconds = Mathf.Max(1.0f, data.MinAttackIntervalSeconds),
            TigerMaximumAttackIntervalSeconds = Mathf.Max(
                data.MinAttackIntervalSeconds,
                data.MaxAttackIntervalSeconds)
        };
        enemy.AddChild(behavior);
    }

    private sealed class EnemyCatalogDocument
    {
        public EnemyCatalogDocument()
        {
        }

        public List<EnemyData>? EnemyTypes { get; set; }
    }
}
