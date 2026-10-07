using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;
using ConquerOfDarkness;
using Sinerys.Vision.Core.Spatial;

namespace Sinerys.Tests;

public partial class ScaleTestRunner : Node
{
	private const int SamplesPerScenario = 180;
	private const int WarmupFramesPerScenario = 120;
	private const int MaximumSpawnBatch = 64;

	private readonly List<double> _frameTimesMs = new();
	private readonly List<double> _elapsedFrameTimesMs = new();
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
			_frameTimesMs.Add(Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0);
			_elapsedFrameTimesMs.Add(delta * 1000.0);
		}
	}

	private async void StartSuite()
	{
		try
		{
			RunFaultInjectionProbe();
			CreateBenchmarkSpawner();
			await RunScenario(10, 33.0);
			if (_failures > 0)
			{
				GetTree().Quit(1);
				return;
			}
			await RunScenario(100, 33.0);
			if (_failures > 0)
			{
				GetTree().Quit(1);
				return;
			}
			await RunScenario(1000, 33.0);
			if (_failures > 0)
			{
				GetTree().Quit(1);
				return;
			}
			RunLargeSpatialIndexCase(10000);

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

		var player = new CharacterBody3D
		{
			Name = "BenchmarkPlayer",
			CollisionMask = 5
		};
		player.AddToGroup("Player");
		player.AddChild(new CollisionShape3D
		{
			Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f },
			Position = new Vector3(0.0f, 0.9f, 0.0f)
		});
		_benchmarkRoot.AddChild(player);

		var floor = new StaticBody3D
		{
			Name = "BenchmarkFloor",
			CollisionLayer = 1,
			CollisionMask = 0,
			Position = new Vector3(0.0f, -0.5f, 0.0f)
		};
		floor.AddChild(new CollisionShape3D
		{
			Shape = new BoxShape3D { Size = new Vector3(1024.0f, 1.0f, 1024.0f) }
		});
		_benchmarkRoot.AddChild(floor);

		_entities = new Node3D { Name = "BenchmarkEntities" };
		_benchmarkRoot.AddChild(_entities);

		_spawner = new EnemySpawner
		{
			Name = "BenchmarkEnemySpawner",
			EnemyScenePath = "res://Scenes/Enemies/Enemy.tscn",
			PlayerPath = new NodePath("../BenchmarkPlayer"),
			EntitiesParentPath = new NodePath("../BenchmarkEntities"),
			AnimatedSpritePath = new NodePath(string.Empty),
			SecondsBetweenSpawns = 0.0f,
			MaximumSpawnsPerFrame = MaximumSpawnBatch
		};
		_benchmarkRoot.AddChild(_spawner);
	}

	private async Task RunScenario(int entityCount, double? maximumP95Milliseconds)
	{
		if (_spawner is null || _entities is null)
		{
			throw new InvalidOperationException("Benchmark spawner was not initialized.");
		}

		_spawner.DespawnAll();
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

		GD.Print($"=== SCALE {entityCount}: spawning ===");
		int targetCount = entityCount;
		int remaining = entityCount;
		int spawnWaitFrames = 0;
		while (remaining > 0)
		{
			int batch = Math.Min(MaximumSpawnBatch, remaining);
			_spawner.RequestSpawn(batch);
			remaining -= batch;
			int batchTarget = _spawner.ActiveEnemyCount + batch;
			while (_spawner.ActiveEnemyCount < batchTarget)
			{
				if (++spawnWaitFrames > 10_000)
				{
					throw new TimeoutException($"EnemySpawner stopped before creating {targetCount} entities.");
				}

				await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			}
		}

		for (int warmupFrame = 0; warmupFrame < WarmupFramesPerScenario; warmupFrame++)
		{
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		}

		_frameTimesMs.Clear();
		_elapsedFrameTimesMs.Clear();
		BenchmarkSpatialQueries(_entities, entityCount);
		int generationZeroBefore = GC.CollectionCount(0);
		_recordFrames = true;
		for (int sample = 0; sample < SamplesPerScenario; sample++)
		{
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
		}
		_recordFrames = false;

		double p95EngineProcess = CalculateP95(_frameTimesMs);
		double p95FrameTime = CalculateP95(_elapsedFrameTimesMs);
		double elapsedSeconds = Sum(_elapsedFrameTimesMs) / 1000.0;
		int generationZeroCollections = GC.CollectionCount(0) - generationZeroBefore;
		double generationZeroPerMinute = elapsedSeconds <= 0.0
			? 0.0
			: generationZeroCollections * 60.0 / elapsedSeconds;
		double managedMemoryMegabytes = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
		string threshold = maximumP95Milliseconds.HasValue
			? $"; target<{maximumP95Milliseconds.Value:F1}ms"
			: "; no hard p95 limit";

		GD.Print(
			$"SCALE {entityCount}: p95_frame={p95FrameTime:F3}ms; " +
			$"p95_engine_process={p95EngineProcess:F3}ms; " +
			$"Gen0/min={generationZeroPerMinute:F1}; " +
			$"managed_memory={managedMemoryMegabytes:F2}MiB{threshold}");

		if (_spawner.ActiveEnemyCount != targetCount)
		{
			_failures++;
			GD.PushError($"SCALE {entityCount}: expected {targetCount} active entities, found {_spawner.ActiveEnemyCount}.");
		}
		else if (maximumP95Milliseconds.HasValue && p95FrameTime >= maximumP95Milliseconds.Value)
		{
			_failures++;
			GD.PushError($"SCALE {entityCount}: p95 {p95FrameTime:F3}ms exceeded {maximumP95Milliseconds.Value:F1}ms.");
		}
		else
		{
			GD.Print($"SCALE {entityCount}: PASS");
		}
	}

	private static void BenchmarkSpatialQueries(Node3D entities, int expectedCount)
	{
		var index = new QuadTree<EnemyController>(
			new Rect2(-512.0f, -512.0f, 1024.0f, 1024.0f),
			maxDepth: 6,
			maxEntitiesPerNode: 8);
		foreach (Node child in entities.GetChildren())
		{
			if (child is EnemyController enemy && enemy.IsInGroup("Enemies"))
			{
				Vector3 position = enemy.GlobalPosition;
				if (!index.Insert(new Vector2(position.X, position.Z), enemy))
					throw new InvalidOperationException("Enemy position fell outside the spatial index bounds.");
			}
		}

		if (index.Count != expectedCount)
			throw new InvalidOperationException($"Spatial index expected {expectedCount} entries, got {index.Count}.");

		var results = new List<EnemyController>();
		var queryTimes = new double[SamplesPerScenario];
		for (int sample = 0; sample < queryTimes.Length; sample++)
		{
			results.Clear();
			var stopwatch = Stopwatch.StartNew();
			index.QueryRadius(Vector2.Zero, 24.0f, results);
			stopwatch.Stop();
			queryTimes[sample] = stopwatch.Elapsed.TotalMilliseconds;
		}

		Array.Sort(queryTimes);
		int p95Index = Math.Clamp((int)Math.Ceiling(queryTimes.Length * 0.95) - 1, 0, queryTimes.Length - 1);
		GD.Print(
			$"SPATIAL_QUERY entities={expectedCount} p95={queryTimes[p95Index]:F4}ms " +
			$"last_result_count={results.Count}");
	}

	private static void RunLargeSpatialIndexCase(int entityCount)
	{
		var index = new QuadTree<int>(new Rect2(-512.0f, -512.0f, 1024.0f, 1024.0f));
		for (int i = 0; i < entityCount; i++)
		{
			float x = ((i * 73) % 1000) - 500.0f;
			float y = ((i * 137) % 1000) - 500.0f;
			if (!index.Insert(new Vector2(x, y), i))
				throw new InvalidOperationException($"Failed to index entity {i}.");
		}

		var results = new List<int>();
		var queryTimes = new double[SamplesPerScenario];
		for (int sample = 0; sample < queryTimes.Length; sample++)
		{
			results.Clear();
			var stopwatch = Stopwatch.StartNew();
			index.QueryRadius(Vector2.Zero, 128.0f, results);
			stopwatch.Stop();
			queryTimes[sample] = stopwatch.Elapsed.TotalMilliseconds;
		}

		Array.Sort(queryTimes);
		int p95Index = Math.Clamp((int)Math.Ceiling(queryTimes.Length * 0.95) - 1, 0, queryTimes.Length - 1);
		double p95Milliseconds = queryTimes[p95Index];
		GD.Print($"SCALE_INDEX_ONLY entities={entityCount} query_p95={p95Milliseconds:F4}ms");
		if (p95Milliseconds >= 33.0)
			throw new InvalidOperationException($"10,000-entry spatial query p95 exceeded 33 ms: {p95Milliseconds:F4}.");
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
