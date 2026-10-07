using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public sealed class NarrativeNode
{
	public StringName Id { get; }
	public StringName Layer { get; }
	public Godot.Collections.Array<StringName> Choices { get; } = new();
	public Godot.Collections.Dictionary<StringName, StringName> Transitions { get; } = new();
	public Godot.Collections.Dictionary<StringName, float> ResonanceDeltas { get; } = new();

	public NarrativeNode(StringName id, StringName layer)
	{
		Id = id;
		Layer = layer;
	}
}

[GlobalClass]
public partial class ArTonelicoNarrativeDirector : Node
{
	[Signal]
	public delegate void NodeRegisteredEventHandler(StringName nodeId);

	[Signal]
	public delegate void NodeChangedEventHandler(StringName nodeId, StringName layer);

	[Signal]
	public delegate void DecisionRecordedEventHandler(
		StringName sourceNodeId, StringName choiceId, StringName targetNodeId);

	[Signal]
	public delegate void ResonanceChangedEventHandler(float previous, float current);

	[Signal]
	public delegate void NarrativeActionRejectedEventHandler(StringName id, string reason);

	[Export(PropertyHint.Range, "0,100,1")]
	public float MinimumResonance { get; set; }

	[Export(PropertyHint.Range, "0,100,1")]
	public float MaximumResonance { get; set; } = 100.0f;

	private readonly Dictionary<StringName, NarrativeNode> _nodes = new();
	private NarrativeNode? _currentNode;

	public float Resonance { get; private set; } = 50.0f;
	public StringName CurrentNodeId => _currentNode?.Id ?? new StringName();
	public Godot.Collections.Array<StringName> DecisionHistory { get; } = new();
	public int RegisteredNodeCount => _nodes.Count;

	public bool RegisterNode(NarrativeNode node)
	{
		if (node is null || string.IsNullOrWhiteSpace(node.Id.ToString()) ||
			string.IsNullOrWhiteSpace(node.Layer.ToString()))
		{
			return Reject(new StringName(), "Narrative node ID and layer are required.");
		}

		if (_nodes.ContainsKey(node.Id))
		{
			return Reject(node.Id, "Narrative node is already registered.");
		}

		foreach (StringName choiceId in node.Choices)
		{
			if (!node.Transitions.ContainsKey(choiceId) ||
				!node.ResonanceDeltas.ContainsKey(choiceId))
			{
				return Reject(choiceId, "Every choice requires a transition and resonance delta.");
			}

			if (!float.IsFinite(node.ResonanceDeltas[choiceId]))
			{
				return Reject(choiceId, "Resonance delta must be finite.");
			}
		}

		_nodes.Add(node.Id, node);
		EmitSignal(SignalName.NodeRegistered, node.Id);
		return true;
	}

	public bool Start(StringName nodeId)
	{
		if (!_nodes.TryGetValue(nodeId, out NarrativeNode? node) || node is null)
		{
			return Reject(nodeId, "Narrative node is not registered.");
		}

		_currentNode = node;
		EmitSignal(SignalName.NodeChanged, node.Id, node.Layer);
		return true;
	}

	public bool Choose(StringName choiceId)
	{
		if (_currentNode is null || !_currentNode.Choices.Contains(choiceId))
		{
			return Reject(choiceId, "Choice is not available in the current node.");
		}

		if (!_currentNode.Transitions.TryGetValue(choiceId, out StringName? targetId) ||
			targetId is null ||
			!_nodes.TryGetValue(targetId, out NarrativeNode? target) || target is null)
		{
			return Reject(choiceId, "Choice target is not registered.");
		}

		float delta = _currentNode.ResonanceDeltas[choiceId];
		float previousResonance = Resonance;
		float minimum = Mathf.Min(MinimumResonance, MaximumResonance);
		float maximum = Mathf.Max(MinimumResonance, MaximumResonance);
		Resonance = Mathf.Clamp(Resonance + delta, minimum, maximum);
		DecisionHistory.Add(choiceId);
		EmitSignal(SignalName.DecisionRecorded, _currentNode.Id, choiceId, target.Id);
		if (!Mathf.IsEqualApprox(previousResonance, Resonance))
		{
			EmitSignal(SignalName.ResonanceChanged, previousResonance, Resonance);
		}

		_currentNode = target;
		EmitSignal(SignalName.NodeChanged, target.Id, target.Layer);
		return true;
	}

	public void SetResonance(float value)
	{
		if (!float.IsFinite(value))
		{
			throw new ArgumentOutOfRangeException(nameof(value));
		}

		float minimum = Mathf.Min(MinimumResonance, MaximumResonance);
		float maximum = Mathf.Max(MinimumResonance, MaximumResonance);
		float clamped = Mathf.Clamp(value, minimum, maximum);
		if (Mathf.IsEqualApprox(Resonance, clamped))
		{
			return;
		}

		float previous = Resonance;
		Resonance = clamped;
		EmitSignal(SignalName.ResonanceChanged, previous, Resonance);
	}

	private bool Reject(StringName id, string reason)
	{
		EmitSignal(SignalName.NarrativeActionRejected, id, reason);
		return false;
	}
}