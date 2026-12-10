using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Convergence.Binders;
using Convergence.Core;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace ConquerOfDarkness;

public partial class EnemyCatalogLoader : Node, ISynapseAgent
{
    public const string CatalogPath = "res://Data/Enemies/Enemy_Template.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly Dictionary<string, EnemyData> _catalog =
        new(StringComparer.OrdinalIgnoreCase);
    private bool _isLoaded;

    public static EnemyCatalogLoader? Instance { get; private set; }
    public string AgentName => "Enemy_Catalog_Synapse";
    public AgentBias Bias => AgentBias.Gameplay;
    public bool IsActive { get; set; } = true;
    public int LoadedCount => _catalog.Count;
    public IReadOnlyCollection<EnemyData> Enemies => _catalog.Values;

    public override void _EnterTree()
    {
        if (Instance is not null && Instance != this && GodotObject.IsInstanceValid(Instance))
            throw new InvalidOperationException("Only one EnemyCatalogLoader may be active.");

        Instance = this;
    }

    public override void _Ready() => LoadCatalog();

    public void InitializeSynapse() => LoadCatalog();

    public void SynapseProcess(double delta, GlobalTelemetry telemetry) { }

    public void ShutdownSynapse() { }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    public int LoadCatalog()
    {
        if (_isLoaded)
            return _catalog.Count;
        if (!GodotFileAccess.FileExists(CatalogPath))
            throw new FileNotFoundException($"Enemy template catalog was not found: '{CatalogPath}'.");

        string json = GodotFileAccess.GetFileAsString(CatalogPath);
        if (!JsonSynapseAgent.TryValidateContentJson(json, out string error))
            throw new InvalidDataException($"Enemy template catalog '{CatalogPath}' is invalid: {error}.");
        using JsonDocument document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("bestiary", out JsonElement bestiary) ||
            bestiary.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException(
                $"Enemy template catalog '{CatalogPath}' must contain a bestiary object.");
        }

        var parsedCatalog = new Dictionary<string, EnemyData>(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty category in bestiary.EnumerateObject())
        {
            if (category.Value.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException(
                    $"Enemy category '{category.Name}' must be an array of enemy records.");

            List<EnemyData?>? enemies = JsonSerializer.Deserialize<List<EnemyData?>>(
                category.Value.GetRawText(),
                JsonOptions);
            if (enemies is null)
                throw new InvalidDataException($"Enemy category '{category.Name}' could not be read.");

            foreach (EnemyData? enemy in enemies)
            {
                if (enemy is null ||
                    string.IsNullOrWhiteSpace(enemy.Id) ||
                    string.IsNullOrWhiteSpace(enemy.Name) ||
                    enemy.TemplateHitPoints is not > 0 ||
                    string.IsNullOrWhiteSpace(enemy.Spawn))
                {
                    throw new InvalidDataException(
                        $"Enemy category '{category.Name}' contains an incomplete record.");
                }

                enemy.Health = enemy.TemplateHitPoints.Value;
                enemy.Weakness = enemy.WeakPoint;
                enemy.Biomes = new[] { enemy.Spawn };
                enemy.Drops.Items = enemy.Loot;
                enemy.CatalogCategory = category.Name;

                if (!parsedCatalog.TryAdd(enemy.Id, enemy))
                    throw new InvalidDataException($"Enemy catalog contains duplicate id '{enemy.Id}'.");
            }
        }

        _catalog.Clear();
        foreach ((string id, EnemyData enemy) in parsedCatalog)
            _catalog.Add(id, enemy);

        int declaredCount = root.TryGetProperty("total", out JsonElement totalElement) &&
            totalElement.TryGetInt32(out int total)
                ? total
                : _catalog.Count;

        if (declaredCount != _catalog.Count)
        {
            GD.PushWarning(
                $"[EnemyCatalogLoader] Catalog declares {declaredCount} enemies but contains " +
                $"{_catalog.Count} complete records. Referenced external records were not supplied.");
        }

        _isLoaded = true;
        GD.Print($"[EnemyCatalogLoader] Loaded {_catalog.Count} enemy records from {CatalogPath}.");
        return _catalog.Count;
    }

    public EnemyData? GetEnemy(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            throw new ArgumentException("Enemy id cannot be empty.", nameof(id));

        return _catalog.TryGetValue(id, out EnemyData? enemy) ? enemy : null;
    }

    public IReadOnlyCollection<EnemyData> GetAllEnemies() => _catalog.Values;
}
