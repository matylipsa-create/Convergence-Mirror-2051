using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.Systems;

public enum InternalWorkflowNodeType
{
    Trigger,
    Filter,
    Action
}

public sealed class InternalWorkflowNode
{
    public InternalWorkflowNode(string nodeId, InternalWorkflowNodeType nodeType)
    {
        if (string.IsNullOrWhiteSpace(nodeId))
            throw new ArgumentException("Workflow node id cannot be empty.", nameof(nodeId));

        NodeId = nodeId;
        NodeType = nodeType;
    }

    public string NodeId { get; }
    public InternalWorkflowNodeType NodeType { get; }
    public Dictionary<string, object> Parameters { get; } = new(StringComparer.Ordinal);
    public Func<IReadOnlyDictionary<string, object>, bool>? Filter { get; init; }
    public Action<IReadOnlyDictionary<string, object>>? ExecutionLogic { get; init; }
    public List<string> NextNodeIds { get; } = new();
}

public partial class InternalWorkflowEngine : Node
{
    private readonly Dictionary<string, InternalWorkflowNode> _nodes =
        new(StringComparer.Ordinal);
    private readonly HashSet<string> _executingNodes = new(StringComparer.Ordinal);
    private readonly List<string> _executionPath = new();
    private int _executedNodeCount;

    [Export(PropertyHint.Range, "1,1024,1")]
    public int MaximumNodesPerExecution { get; set; } = 128;

    [Export]
    public bool TraceExecution { get; set; }

    public int RegisteredNodeCount => _nodes.Count;

    public void RegisterNode(InternalWorkflowNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!_nodes.TryAdd(node.NodeId, node))
            throw new InvalidOperationException($"Workflow node '{node.NodeId}' is already registered.");
        ValidateNode(node);
    }

    public bool TryGetNode(string nodeId, out InternalWorkflowNode? node)
    {
        if (string.IsNullOrWhiteSpace(nodeId))
            throw new ArgumentException("Workflow node id cannot be empty.", nameof(nodeId));
        return _nodes.TryGetValue(nodeId, out node);
    }

    public void TriggerEvent(string nodeId, Dictionary<string, object> payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        TriggerEvent(nodeId, (IReadOnlyDictionary<string, object>)payload);
    }

    public void TriggerEvent(string nodeId, IReadOnlyDictionary<string, object> payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (string.IsNullOrWhiteSpace(nodeId))
            throw new ArgumentException("Workflow start node id cannot be empty.", nameof(nodeId));
        if (MaximumNodesPerExecution <= 0)
            throw new InvalidOperationException("MaximumNodesPerExecution must be positive.");
        if (!_nodes.ContainsKey(nodeId))
            throw new KeyNotFoundException($"Workflow start node '{nodeId}' is not registered.");
        if (_executingNodes.Count != 0)
            throw new InvalidOperationException("Nested workflow executions are not supported.");

        _executionPath.Clear();
        _executedNodeCount = 0;
        try
        {
            ExecuteNode(nodeId, payload);
        }
        finally
        {
            _executingNodes.Clear();
            _executionPath.Clear();
        }
    }

    private void ExecuteNode(string nodeId, IReadOnlyDictionary<string, object> payload)
    {
        if (_executedNodeCount >= MaximumNodesPerExecution)
            throw new InvalidOperationException(
                $"Workflow exceeded its {MaximumNodesPerExecution}-node execution limit.");
        if (!_nodes.TryGetValue(nodeId, out InternalWorkflowNode? node))
            throw new KeyNotFoundException($"Workflow node '{nodeId}' is not registered.");
        if (!_executingNodes.Add(nodeId))
            throw new InvalidOperationException($"Workflow cycle detected at node '{nodeId}'.");

        _executionPath.Add(nodeId);
        _executedNodeCount++;
        try
        {
            if (node.NodeType == InternalWorkflowNodeType.Filter &&
                node.Filter?.Invoke(payload) != true)
                return;

            node.ExecutionLogic?.Invoke(payload);
            if (TraceExecution)
                GD.Print($"[InternalWorkflowEngine] Node executed: {node.NodeId} ({node.NodeType}).");
            foreach (string nextNodeId in node.NextNodeIds)
                ExecuteNode(nextNodeId, payload);
        }
        finally
        {
            _executionPath.RemoveAt(_executionPath.Count - 1);
            _executingNodes.Remove(nodeId);
        }
    }

    private void ValidateNode(InternalWorkflowNode node)
    {
        if (node.NodeType == InternalWorkflowNodeType.Filter && node.Filter is null)
        {
            _nodes.Remove(node.NodeId);
            throw new ArgumentException(
                $"Filter node '{node.NodeId}' requires a filter predicate.", nameof(node));
        }
        if (node.NodeType is InternalWorkflowNodeType.Trigger or InternalWorkflowNodeType.Action &&
            node.ExecutionLogic is null)
        {
            _nodes.Remove(node.NodeId);
            throw new ArgumentException(
                $"{node.NodeType} node '{node.NodeId}' requires execution logic.", nameof(node));
        }

        foreach (string nextNodeId in node.NextNodeIds)
        {
            if (string.IsNullOrWhiteSpace(nextNodeId))
            {
                _nodes.Remove(node.NodeId);
                throw new ArgumentException(
                    $"Workflow node '{node.NodeId}' contains an empty connection.", nameof(node));
            }
        }
    }
}
