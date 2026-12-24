using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class ZoneBinder : Node
{
	private static readonly byte[] RowByZoneId = { 0, 1, 2 };
	private static readonly StringName ZoneChangedEvent = new("world.zone_changed");
	private readonly AudioStreamPlayer?[] _zoneLayers = new AudioStreamPlayer?[3];
	private Orchestrator? _orchestrator;

	[Export]
	public NodePath Zone0LayerPath { get; set; } = new("../AmbientLayer");

	[Export]
	public NodePath Zone1LayerPath { get; set; } = new("../IntensityLayer");

	[Export]
	public NodePath Zone2LayerPath { get; set; } = new("../PercussionLayer");

	[Export(PropertyHint.Range, "0,2,1")]
	public int DefaultZoneId { get; set; }

	public int CurrentZoneId { get; private set; } = -1;
	public int CurrentRowIndex { get; private set; } = -1;

	public override void _Ready()
	{
		if (DefaultZoneId is < 0 or > 2)
			throw new InvalidOperationException("ZoneBinder DefaultZoneId must be in the range 0..2.");

		_zoneLayers[0] = GetNodeOrNull<AudioStreamPlayer>(Zone0LayerPath);
		_zoneLayers[1] = GetNodeOrNull<AudioStreamPlayer>(Zone1LayerPath);
		_zoneLayers[2] = GetNodeOrNull<AudioStreamPlayer>(Zone2LayerPath);
		for (int index = 0; index < _zoneLayers.Length; index++)
		{
			if (_zoneLayers[index] is null)
				throw new InvalidOperationException($"ZoneBinder layer {index} is not assigned.");
		}

		_orchestrator = GetNodeOrNull<Orchestrator>("/root/Orchestrator");
		if (_orchestrator is not null)
			_orchestrator.GameEventRaised += OnGameEventRaised;

		ApplyZoneId(DefaultZoneId);
	}

	public override void _ExitTree()
	{
		if (_orchestrator is not null && GodotObject.IsInstanceValid(_orchestrator))
			_orchestrator.GameEventRaised -= OnGameEventRaised;
	}

	public int ApplyZoneId(int zoneId)
	{
		if (zoneId is < 0 or > 2)
			throw new ArgumentOutOfRangeException(nameof(zoneId));

		int rowIndex = RowByZoneId[zoneId];
		for (int index = 0; index < _zoneLayers.Length; index++)
		{
			AudioStreamPlayer layer = _zoneLayers[index]
				?? throw new InvalidOperationException($"ZoneBinder layer {index} is not assigned.");
			layer.StreamPaused = index != rowIndex;
		}

		CurrentZoneId = zoneId;
		CurrentRowIndex = rowIndex;
		return rowIndex;
	}

	private void OnGameEventRaised(StringName eventName, Variant payload)
	{
		if (eventName == ZoneChangedEvent)
			ApplyZoneId((int)payload);
	}
}
