using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum TransitionPhase
{
    Idle,
    Unloading,
    Loading,
    Activating,
    Failed
}

public readonly struct TransitionRequest
{
    public TransitionRequest(string subsystemId, string scenePath, Action<Node?>? onComplete = null)
    {
        SubsystemId = subsystemId;
        ScenePath = scenePath;
        OnComplete = onComplete;
    }

    public string SubsystemId { get; }
    public string ScenePath { get; }
    public Action<Node?>? OnComplete { get; }
}

public partial class SubsystemTransitionManager : Node
{
    private readonly Queue<TransitionRequest> _pending = new();
    private TransitionRequest? _current;
    private TransitionPhase _phase = TransitionPhase.Idle;
    private readonly SubsystemLoader _loader;
    private readonly SubsystemStateManager _stateManager;

    public SubsystemTransitionManager(SubsystemLoader loader, SubsystemStateManager stateManager)
    {
        _loader = loader ?? throw new ArgumentNullException(nameof(loader));
        _stateManager = stateManager ?? throw new ArgumentNullException(nameof(stateManager));
    }

    public bool RequestTransition(string subsystemId, string scenePath, Action<Node?>? onComplete = null)
    {
        if (string.IsNullOrWhiteSpace(subsystemId) || string.IsNullOrWhiteSpace(scenePath))
        {
            return false;
        }

        _pending.Enqueue(new TransitionRequest(subsystemId, scenePath, onComplete));
        return true;
    }

    public override void _Process(double delta)
    {
        if (_current is null)
        {
            if (_pending.Count == 0)
            {
                return;
            }

            _current = _pending.Dequeue();
            _phase = TransitionPhase.Unloading;
            BeginTransition(_current.Value);
            return;
        }

        UpdateTransition();
    }

    private void BeginTransition(TransitionRequest request)
    {
        _stateManager.EnsureState(request.SubsystemId, request.ScenePath);
        _stateManager.MarkLoading(request.SubsystemId, request.ScenePath, 0.0f);
        foreach (string subsystemId in new List<string>(_loader.ActiveSubsystems.Keys))
        {
            if (subsystemId.Equals(request.SubsystemId, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _loader.Unload(subsystemId);
            _stateManager.MarkInactive(subsystemId);
        }
    }

    private void UpdateTransition()
    {
        if (_current is null)
        {
            return;
        }

        TransitionRequest request = _current.Value;

        if (_phase == TransitionPhase.Unloading)
        {
            _phase = TransitionPhase.Loading;
        }

        if (_phase == TransitionPhase.Loading)
        {
            if (!TryLoadScene(request.ScenePath, out PackedScene? scene))
            {
                _stateManager.MarkFailed(request.SubsystemId, request.ScenePath, "Failed to load desired scene.");
                _phase = TransitionPhase.Failed;
                CompleteTransition(null);
                return;
            }

            if (scene is null)
            {
                _stateManager.MarkFailed(request.SubsystemId, request.ScenePath, "Loaded resource was null.");
                _phase = TransitionPhase.Failed;
                CompleteTransition(null);
                return;
            }

            _stateManager.MarkLoading(request.SubsystemId, request.ScenePath, 1.0f);
            _phase = TransitionPhase.Activating;

            Node? instantiated = _loader.Activate(request.SubsystemId, request.ScenePath);
            if (instantiated is null)
            {
                _stateManager.MarkFailed(request.SubsystemId, request.ScenePath, "Subsystem activation failed.");
                _phase = TransitionPhase.Failed;
                CompleteTransition(null);
                return;
            }

            long memoryUsage = EstimateMemoryUse(instantiated);
            _stateManager.MarkActive(request.SubsystemId, request.ScenePath, memoryUsage);
            CompleteTransition(instantiated);
            return;
        }

        if (_phase == TransitionPhase.Failed)
        {
            CompleteTransition(null);
        }
    }

    private bool TryLoadScene(string scenePath, out PackedScene? scene)
    {
        scene = null;
        if (string.IsNullOrWhiteSpace(scenePath))
        {
            return false;
        }

        if (!ResourceLoader.Exists(scenePath, "PackedScene"))
        {
            return false;
        }

        Error requestResult = ResourceLoader.LoadThreadedRequest(scenePath, "PackedScene", useSubThreads: true);
        if (requestResult != Error.Ok)
        {
            return false;
        }

        ResourceLoader.ThreadLoadStatus status = ResourceLoader.LoadThreadedGetStatus(scenePath);
        if (status != ResourceLoader.ThreadLoadStatus.Loaded)
        {
            return false;
        }

        scene = ResourceLoader.LoadThreadedGet(scenePath) as PackedScene;
        return scene is not null;
    }

    private void CompleteTransition(Node? node)
    {
        if (_current is null)
        {
            return;
        }

        TransitionRequest request = _current.Value;
        request.OnComplete?.Invoke(node);
        _current = null;
        _phase = TransitionPhase.Idle;
    }

    private static long EstimateMemoryUse(Node instance)
    {
        long memoryUsage = 0L;
        memoryUsage += instance.GetClass() is not null ? 512L : 0L;
        foreach (Node child in instance.GetChildren())
        {
            memoryUsage += 256L;
            if (child is Node3D node3D)
            {
                memoryUsage += 256L + (long)(Math.Abs(node3D.Position.X) * 10.0f);
            }
        }

        return Math.Max(memoryUsage, 0L);
    }
}
