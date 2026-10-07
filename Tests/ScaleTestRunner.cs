using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ConquerOfDarkness;

namespace Sinerys.Tests;

public partial class ScaleTestRunner : Node
{
	private const int SamplesPerScenario = 180;
	private const int MaximumSpawnBatch = 64;

	private readonly List<double> _frameTimesMs = new();
	private Node3D? _benchmarkRoot;
	private Node3D? _entities;
	private EnemySpawner? _spawner;
	private bool _recordFrames;
	private int _failures;

	public override void _Ready()
	{
		Callable.From(StartSuite).CallDeferred();
	}

	public override void _Process(double delta)
	{
		if (_recordFrames)
		{
			_frameTimesMs.Add(delta * 1000.0);
		}
	}

	private async void StartSuite()
	{
		try
		{
			RunFaultInjectionProbe();
			CreateBenchmarkSpawner();
			await RunScenario(100, 16.0);
			await RunScenario(500, 18.0);
			await RunScenario(1000, null);

			GD.Print($"Scale tests: {(_failures == 0 ? "PASS" : "FAIL")}; failures={_failures}.");
			GetTree().Quit(_failures == 0 ? 0 : 1);
		}
		catch (Exception exception)
		{
			_failures++;
			GD.PushError($"Scale test runner failed: {exception}");
			GetTree().Quit(1);
		}
	}

	private void RunFaultInjectionProbe()
	{
		FaultInjection.Enabled = false;
		FaultInjection.TargetSystem = "AI.Decision";
		FaultInjection.MaybeThrow("AI.Decision");

		FaultInjection.Enabled = true;
		bool caught = false;
		try
		{
			FaultInjection.MaybeThrow("AI.Decision");
		}
		catch (FaultInjectedException exception)
		{
			caught = exception.Message == "Fault injected in AI.Decision";
		}
		finally
		{
			FaultInjection.Enabled = false;
			FaultInjection.TargetSystem = string.Empty;
		}

		if (!caught)
		{
			throw new InvalidOperationException("Fault injection was not caught by the harness.");
		}

		GD.Print("FaultInjection probe: PASS; injected exception caught; runner continued.");
	}

	private void CreateBenchmarkSpawner()
	{
		_benchmarkRoot = new Node3D { Name = "ScaleBenchmark" };
		AddChild(_benchmarkRoot);

		Node3D player = new() { Name = "BenchmarkPlayer" };
		player.AddToGroup("Player");
		_benchmarkRoot.AddChild(player);

		_entities = new Node3D { Name = "BenchmarkEntities" };
		_benchmarkRoot.AddChild(_entities);

		_spawner = new EnemySpawner
		{
			Name = "BenchmarkEnemySpawner",
			EnemyScenePath = "res://Scenes/Enemies/Enemy.tscn",
			PlayerPath = new NodePath("../BenchmarkPlayer"),
			EntitiesParentPath = new NodePath("../BenchmarkEntities"),
			AnimatedSpritePath = new NodePath(string.Empty),
			SecondsBetweenSpawns = 0.0f
		};
		_benchmarkRoot.AddChild(_spawner);
	}

	private async Task RunScenario(int entityCount, double? maximumP95Milliseconds)
	{
		if (_spawner is null || _entities is null)
		{
			throw new InvalidOperationException("Benchmark spawner was not initialized.");
		}

		foreach (Node entity in _entities.GetChildren())
		{
			entity.QueueFree();
		}

		if (_entities.GetChildCount() > 0)
		{
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		}

		GD.Print($"=== SCALE {entityCount}: spawning ===");
		int targetCount = entityCount;
		int remaining = entityCount;
		int spawnWaitFrames = 0;
		while (remaining > 0)
		{
			int batch = Math.Min(MaximumSpawnBatch, remaining);
			_spawner.RequestSpawn(batch);
			remaining -= batch;
			int batchTarget = _entities.GetChildCount() + batch;
			while (_entities.GetChildCount() < batchTarget)
			{
				if (++spawnWaitFrames > 10_000)
				{
					throw new TimeoutException($"EnemySpawner stopped before creating {targetCount} entities.");
				}

				await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			}
		}

		for (int warmupFrame = 0; warmupFrame < 12; warmupFrame++)
		{
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		}

		_frameTimesMs.Clear();
		int generationZeroBefore = GC.CollectionCount(0);
		_recordFrames = true;
		for (int sample = 0; sample < SamplesPerScenario; sample++)
		{
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		}
		_recordFrames = false;

		double p95 = CalculateP95(_frameTimesMs);
		double elapsedSeconds = Sum(_frameTimesMs) / 1000.0;
		int generationZeroCollections = GC.CollectionCount(0) - generationZeroBefore;
		double generationZeroPerMinute = elapsedSeconds <= 0.0
			? 0.0
			: generationZeroCollections * 60.0 / elapsedSeconds;
		double managedMemoryMegabytes = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
		string threshold = maximumP95Milliseconds.HasValue
			? $"; target<{maximumP95Milliseconds.Value:F1}ms"
			: "; no hard p95 limit";

		GD.Print(
			$"SCALE {entityCount}: p95={p95:F3}ms; Gen0/min={generationZeroPerMinute:F1}; " +
			$"managed_memory={managedMemoryMegabytes:F2}MiB{threshold}");

		if (_entities.GetChildCount() != targetCount)
		{
			_failures++;
			GD.PushError($"SCALE {entityCount}: expected {targetCount} entities, found {_entities.GetChildCount()}.");
		}
		else if (maximumP95Milliseconds.HasValue && p95 >= maximumP95Milliseconds.Value)
		{
			_failures++;
			GD.PushError($"SCALE {entityCount}: p95 {p95:F3}ms exceeded {maximumP95Milliseconds.Value:F1}ms.");
		}
		else
		{
			GD.Print($"SCALE {entityCount}: PASS");
		}
	}

	private static double CalculateP95(List<double> samples)
	{
		if (samples.Count == 0)
		{
			throw new InvalidOperationException("No frame-time samples were collected.");
		}

		double[] ordered = samples.ToArray();
		Array.Sort(ordered);
		int index = Math.Clamp((int)Math.Ceiling(ordered.Length * 0.95) - 1, 0, ordered.Length - 1);
		return ordered[index];
	}

	private static double Sum(List<double> values)
	{
		double total = 0.0;
		foreach (double value in values)
		{
			total += value;
		}

		return total;
	}
}
