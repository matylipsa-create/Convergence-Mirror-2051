using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum SubsystemStateKind
{
    Inactive,
    Loading,
    Active,
    Unloading,
    Failed
}

public sealed class SubsystemRuntimeState
{
    public string Id { get; set; } = string.Empty;
    public string ScenePath { get; set; } = string.Empty;
    public SubsystemStateKind State { get; set; } = SubsystemStateKind.Inactive;
    public float Progress { get; set; } = 0.0f;
    public long MemoryUsageBytes { get; set; }
    public DateTimeOffset LastUpdatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public Dictionary<string, Variant> Snapshot { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class SubsystemStateManager
{
    private readonly Dictionary<string, SubsystemRuntimeState> _states = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, SubsystemRuntimeState> States => _states;

    public SubsystemRuntimeState EnsureState(string id, string scenePath)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Subsystem id cannot be empty.", nameof(id));
        }

        if (!_states.TryGetValue(id, out SubsystemRuntimeState? state))
        {
            state = new SubsystemRuntimeState
            {
                Id = id,
                ScenePath = scenePath,
                State = SubsystemStateKind.Inactive,
                Progress = 0.0f,
                LastUpdatedUtc = DateTimeOffset.UtcNow
            };
            _states[id] = state;
        }

        if (!string.IsNullOrWhiteSpace(scenePath))
        {
            state.ScenePath = scenePath;
        }

        state.LastUpdatedUtc = DateTimeOffset.UtcNow;
        return state;
    }

    public void MarkLoading(string id, string scenePath, float progress = 0.0f)
    {
        SubsystemRuntimeState state = EnsureState(id, scenePath);
        state.State = SubsystemStateKind.Loading;
        state.Progress = Mathf.Clamp(progress, 0.0f, 1.0f);
        state.LastUpdatedUtc = DateTimeOffset.UtcNow;
    }

    public void MarkActive(string id, string scenePath, long memoryUsageBytes)
    {
        SubsystemRuntimeState state = EnsureState(id, scenePath);
        state.State = SubsystemStateKind.Active;
        state.Progress = 1.0f;
        state.MemoryUsageBytes = memoryUsageBytes;
        state.LastUpdatedUtc = DateTimeOffset.UtcNow;
    }

    public void MarkInactive(string id)
    {
        if (!_states.TryGetValue(id, out SubsystemRuntimeState? state))
        {
            return;
        }

        state.State = SubsystemStateKind.Inactive;
        state.Progress = 0.0f;
        state.MemoryUsageBytes = 0L;
        state.LastUpdatedUtc = DateTimeOffset.UtcNow;
    }

    public void MarkFailed(string id, string scenePath, string reason)
    {
        SubsystemRuntimeState state = EnsureState(id, scenePath);
        state.State = SubsystemStateKind.Failed;
        state.Progress = 0.0f;
        state.Snapshot["failure_reason"] = reason;
        state.LastUpdatedUtc = DateTimeOffset.UtcNow;
    }

    public void UpdateSnapshot(string id, string key, Variant value)
    {
        if (!_states.TryGetValue(id, out SubsystemRuntimeState? state))
        {
            return;
        }

        state.Snapshot[key] = value;
        state.LastUpdatedUtc = DateTimeOffset.UtcNow;
    }

    public Godot.Collections.Dictionary ExportSnapshot()
    {
        Godot.Collections.Dictionary snapshot = new();
        foreach (KeyValuePair<string, SubsystemRuntimeState> kvp in _states)
        {
            Godot.Collections.Dictionary stateJson = new()
            {
                ["id"] = kvp.Value.Id,
                ["scene_path"] = kvp.Value.ScenePath,
                ["state"] = kvp.Value.State.ToString(),
                ["progress"] = kvp.Value.Progress,
                ["memory_usage_bytes"] = kvp.Value.MemoryUsageBytes,
                ["last_updated_utc"] = kvp.Value.LastUpdatedUtc.ToString("O")
            };

            foreach (KeyValuePair<string, Variant> pair in kvp.Value.Snapshot)
            {
                stateJson[pair.Key] = pair.Value;
            }

            snapshot[kvp.Key] = stateJson;
        }

        return snapshot;
    }
}
