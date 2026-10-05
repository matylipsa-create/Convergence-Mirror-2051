using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum GameSubsystemId
{
    Shelter,
    Campaign,
    Horde,
    Arena
}

public sealed class GameSubsystemManifest
{
    public string Id { get; set; } = string.Empty;
    public string ScenePath { get; set; } = string.Empty;
    public string[] Dependencies { get; set; } = Array.Empty<string>();
    public bool IsOptional { get; set; }
    public float MemoryBudgetMb { get; set; }

    public static GameSubsystemManifest FromJson(Godot.Collections.Dictionary data)
    {
        GameSubsystemManifest manifest = new();
        if (data.TryGetValue("id", out Variant idVariant) && idVariant.VariantType == Variant.Type.String)
        {
            manifest.Id = idVariant.AsString();
        }

        if (data.TryGetValue("scene_path", out Variant pathVariant) && pathVariant.VariantType == Variant.Type.String)
        {
            manifest.ScenePath = pathVariant.AsString();
        }

        if (data.TryGetValue("dependencies", out Variant dependenciesVariant) && dependenciesVariant.VariantType == Variant.Type.Array)
        {
            List<string> dependencies = new();
            foreach (Variant item in dependenciesVariant.AsGodotArray())
            {
                if (item.VariantType == Variant.Type.String)
                {
                    dependencies.Add(item.AsString());
                }
            }

            manifest.Dependencies = dependencies.ToArray();
        }

        if (data.TryGetValue("optional", out Variant optionalVariant) && optionalVariant.VariantType == Variant.Type.Bool)
        {
            manifest.IsOptional = optionalVariant.AsBool();
        }

        if (data.TryGetValue("memory_budget_mb", out Variant memoryVariant) &&
            (memoryVariant.VariantType == Variant.Type.Float || memoryVariant.VariantType == Variant.Type.Int))
        {
            manifest.MemoryBudgetMb = (float)memoryVariant.AsDouble();
        }

        return manifest;
    }
}

public sealed class SubsystemLoader
{
    private readonly Node _owner;
    private readonly Dictionary<string, Node> _activeSubsystems = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PackedScene> _sceneCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _loadingScenes = new(StringComparer.OrdinalIgnoreCase);

    public SubsystemLoader(Node owner)
    {
        _owner = owner ?? throw new ArgumentNullException(nameof(owner));
    }

    public IReadOnlyDictionary<string, Node> ActiveSubsystems => _activeSubsystems;
    public bool IsLoaded(string subsystemId)
    {
        return !string.IsNullOrWhiteSpace(subsystemId) && _activeSubsystems.ContainsKey(subsystemId);
    }

    public Error Preload(string scenePath)
    {
        if (string.IsNullOrWhiteSpace(scenePath))
        {
            return Error.InvalidParameter;
        }

        if (_sceneCache.ContainsKey(scenePath))
        {
            return Error.Ok;
        }

        if (_loadingScenes.Contains(scenePath))
        {
            return Error.Ok;
        }

        Error status = ResourceLoader.LoadThreadedRequest(scenePath, "PackedScene", useSubThreads: true);
        if (status != Error.Ok)
        {
            return status;
        }

        _loadingScenes.Add(scenePath);
        return Error.Ok;
    }

    public Node? Activate(string subsystemId, string scenePath)
    {
        if (string.IsNullOrWhiteSpace(subsystemId) || string.IsNullOrWhiteSpace(scenePath))
        {
            return null;
        }

        if (_activeSubsystems.TryGetValue(subsystemId, out Node? activeNode) && GodotObject.IsInstanceValid(activeNode))
        {
            return activeNode;
        }

        if (!_sceneCache.TryGetValue(scenePath, out PackedScene? scene) && !TryResolvePackedScene(scenePath, out scene))
        {
            return null;
        }

        if (scene is null)
        {
            return null;
        }

        Node instance = scene.Instantiate();
        if (instance is not Node3D && instance is not Node)
        {
            instance.QueueFree();
            return null;
        }

        _owner.AddChild(instance);
        _activeSubsystems[subsystemId] = instance;
        _sceneCache[scenePath] = scene;
        return instance;
    }

    public bool Unload(string subsystemId)
    {
        if (string.IsNullOrWhiteSpace(subsystemId))
        {
            return false;
        }

        if (!_activeSubsystems.TryGetValue(subsystemId, out Node? activeNode))
        {
            return false;
        }

        if (GodotObject.IsInstanceValid(activeNode))
        {
            activeNode.QueueFree();
        }

        _activeSubsystems.Remove(subsystemId);
        return true;
    }

    public void UnloadAll()
    {
        foreach (string subsystemId in new List<string>(_activeSubsystems.Keys))
        {
            Unload(subsystemId);
        }
    }

    public bool LoadManifest(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return false;
        }

        Variant parsed = Json.ParseString(json);
        if (parsed.VariantType != Variant.Type.Array)
        {
            return false;
        }

        foreach (Variant item in parsed.AsGodotArray())
        {
            if (item.VariantType != Variant.Type.Dictionary)
            {
                continue;
            }

            GameSubsystemManifest manifest = GameSubsystemManifest.FromJson(item.AsGodotDictionary());
            if (string.IsNullOrWhiteSpace(manifest.Id) || string.IsNullOrWhiteSpace(manifest.ScenePath))
            {
                continue;
            }

            Preload(manifest.ScenePath);
        }

        return true;
    }

    private bool TryResolvePackedScene(string scenePath, out PackedScene? scene)
    {
        scene = null;

        ResourceLoader.ThreadLoadStatus status = ResourceLoader.LoadThreadedGetStatus(scenePath);
        if (status == ResourceLoader.ThreadLoadStatus.Loaded)
        {
            scene = ResourceLoader.LoadThreadedGet(scenePath) as PackedScene;
            if (scene is not null)
            {
                _sceneCache[scenePath] = scene;
                _loadingScenes.Remove(scenePath);
                return true;
            }
        }
        else if (status == ResourceLoader.ThreadLoadStatus.InProgress)
        {
            return false;
        }

        if (!ResourceLoader.Exists(scenePath, "PackedScene"))
        {
            return false;
        }

        Error requestStatus = ResourceLoader.LoadThreadedRequest(scenePath, "PackedScene", useSubThreads: true);
        if (requestStatus != Error.Ok)
        {
            return false;
        }

        _loadingScenes.Add(scenePath);
        status = ResourceLoader.LoadThreadedGetStatus(scenePath);
        if (status != ResourceLoader.ThreadLoadStatus.Loaded)
        {
            return false;
        }

        scene = ResourceLoader.LoadThreadedGet(scenePath) as PackedScene;
        if (scene is null)
        {
            return false;
        }

        _sceneCache[scenePath] = scene;
        _loadingScenes.Remove(scenePath);
        return true;
    }
}
