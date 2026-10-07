using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public partial class PhaseSevenTestRunner : Node
{
	private int _failures;
	private int _tests;

	public override void _Ready()
	{
		RunTest("Hard Corps starts idle", TestHardCorpsIdle);
		RunTest("Hard Corps detects running", TestHardCorpsRunning);
		RunTest("Hard Corps detects jumping", TestHardCorpsJumping);
		RunTest("Hard Corps detects dodging", TestHardCorpsDodging);
		RunTest("Aim lock has state priority", TestHardCorpsAimLock);
		RunTest("Aim quantizes to eight and four directions", TestHardCorpsAimDirections);

		RunTest("All dimensional biome profiles resolve", TestBiomeProfiles);
		RunTest("Unknown biome lookup emits failure", TestUnknownBiomeSignal);
		RunTest("Required biome lookup throws when missing", TestBiomeGetOrThrow);
		RunTest("Biome seed is deterministic", TestDeterministicBiomeSeed);
		RunTest("World seed changes generated seed", TestBiomeWorldSeed);
		RunTest("Biome identity contributes to generated seed", TestBiomeIdentitySeed);

		RunTest("Invalid player ID is rejected and signaled", TestSquadInvalidPlayerId);
		RunTest("Host and clients count once", TestSquadPlayerCount);
		RunTest("Squad count tracks distinct assignments", TestSquadDistinctCount);
		RunTest("Player reassignment updates squad count", TestSquadReassignment);
		RunTest("Unregister updates participant and squad counts", TestSquadUnregister);
		RunTest("Client capacity rejection is signaled", TestSquadCapacity);

		RunTest("Narrative requires explicit registration", TestNarrativeExplicitRegistration);
		RunTest("Narrative rejects duplicate node registration", TestNarrativeDuplicateNode);
		RunTest("Narrative rejects incomplete choices", TestNarrativeIncompleteChoice);
		RunTest("Narrative start emits node and layer", TestNarrativeStartSignals);
		RunTest("Narrative choice records history and transitions", TestNarrativeDecisionHistory);
		RunTest("Narrative resonance clamps at both bounds", TestNarrativeResonanceClamp);

		GD.Print($"Phase seven tests: {_tests - _failures}/{_tests} passed.");
		GetTree().Quit(_failures == 0 ? 0 : 1);
	}

	private void TestHardCorpsIdle()
	{
		HardCorpsActionController controller = CreateHardCorpsController();
		Assert(controller.State == HardCorpsActionState.Idle, "Initial state was not Idle.");
	}

	private void TestHardCorpsRunning()
	{
		HardCorpsActionController controller = CreateHardCorpsController();
		controller.UpdateActionState(Vector2.Right, false, false, false);
		Assert(controller.State == HardCorpsActionState.Running, "Movement did not enter Running.");
	}

	private void TestHardCorpsJumping()
	{
		HardCorpsActionController controller = CreateHardCorpsController();
		controller.UpdateActionState(Vector2.Zero, true, false, false);
		Assert(controller.State == HardCorpsActionState.Jumping, "Jump did not enter Jumping.");
	}

	private void TestHardCorpsDodging()
	{
		HardCorpsActionController controller = CreateHardCorpsController();
		controller.UpdateActionState(Vector2.Right, false, true, false);
		Assert(controller.State == HardCorpsActionState.Dodging, "Dodge did not enter Dodging.");
	}

	private void TestHardCorpsAimLock()
	{
		HardCorpsActionController controller = CreateHardCorpsController();
		controller.UpdateActionState(Vector2.Right, true, true, true);
		Assert(controller.State == HardCorpsActionState.Locked, "Aim lock did not take priority.");
		controller.UpdateActionState(Vector2.Zero, false, false, false);
		Assert(controller.State == HardCorpsActionState.Idle, "State did not leave Locked.");
	}

	private void TestHardCorpsAimDirections()
	{
		HardCorpsActionController controller = CreateHardCorpsController();
		List<Vector2> stationaryDirections = new();
		List<Vector2> movingDirections = new();
		for (int index = 0; index < 8; index++)
		{
			float angle = Mathf.Tau * index / 8.0f;
			Vector2 direction = new(Mathf.Cos(angle), Mathf.Sin(angle));
			controller.SetAimDirection(direction, false);
			AddUniqueDirection(stationaryDirections, controller.AimDirection);
			controller.SetAimDirection(direction, true);
			AddUniqueDirection(movingDirections, controller.AimDirection);
		}

		Assert(stationaryDirections.Count == 8,
			$"Expected eight stationary directions, got {stationaryDirections.Count}.");
		Assert(movingDirections.Count == 4,
			$"Expected four moving directions, got {movingDirections.Count}.");
	}

	private void TestBiomeProfiles()
	{
		DimensionalBiomeRegistry registry = CreateBiomeRegistry();
		StringName[] profileIds =
		{
			new("jungla_jurasica"),
			new("silent_hill_inferno"),
			new("cielo_espejo_paralelo"),
			new("JurassicJungle"),
			new("SilentHillInferno"),
			new("ParallelSkyMirror")
		};
		foreach (StringName profileId in profileIds)
		{
			Assert(registry.TryGetProfile(profileId, out DimensionalBiomeProfile? profile) &&
				profile is not null,
				$"Profile '{profileId}' did not resolve.");
		}
	}

	private void TestUnknownBiomeSignal()
	{
		DimensionalBiomeRegistry registry = CreateBiomeRegistry();
		bool lookupReported = false;
		registry.ProfileLookupCompleted += (id, found) =>
			lookupReported = id == new StringName("missing") && !found;
		bool found = registry.TryGetProfile(new StringName("missing"), out DimensionalBiomeProfile? profile);
		Assert(!found && profile is null, "Unknown biome unexpectedly resolved.");
		Assert(lookupReported, "Failed lookup did not emit its result signal.");
	}

	private void TestBiomeGetOrThrow()
	{
		DimensionalBiomeRegistry registry = CreateBiomeRegistry();
		DimensionalBiomeProfile profile = registry.GetProfileOrThrow(new StringName("silent_hill_inferno"));
		Assert(profile.Region == "Silent Hill", "Required profile returned the wrong region.");
		bool threw = false;
		try
		{
			registry.GetProfileOrThrow(new StringName("missing"));
		}
		catch (KeyNotFoundException)
		{
			threw = true;
		}

		Assert(threw, "Missing required profile did not throw.");
	}

	private void TestDeterministicBiomeSeed()
	{
		DimensionalBiomeRegistry registry = CreateBiomeRegistry();
		StringName id = new("jungla_jurasica");
		Assert(registry.GenerateSeedFor(id, 42) == registry.GenerateSeedFor(id, 42),
			"Repeated seed generation produced different results.");
	}

	private void TestBiomeWorldSeed()
	{
		DimensionalBiomeRegistry registry = CreateBiomeRegistry();
		StringName id = new("jungla_jurasica");
		Assert(registry.GenerateSeedFor(id, 42) != registry.GenerateSeedFor(id, 43),
			"Different world seeds produced the same biome seed.");
	}

	private void TestBiomeIdentitySeed()
	{
		DimensionalBiomeRegistry registry = CreateBiomeRegistry();
		Assert(registry.GenerateSeedFor(new StringName("jungla_jurasica"), 42) ==
			registry.GenerateSeedFor(new StringName("JurassicJungle"), 42),
			"Biome alias did not share its canonical seed.");
		Assert(registry.GenerateSeedFor(new StringName("jungla_jurasica"), 42) !=
			registry.GenerateSeedFor(new StringName("silent_hill_inferno"), 42),
			"Different biome identities produced the same seed.");
	}

	private void TestSquadInvalidPlayerId()
	{
		P2PSquadHostAggregator aggregator = CreateSquadAggregator();
		int rejected = 0;
		aggregator.SquadRegistrationRejected += (_, _, _) => rejected++;
		Assert(!aggregator.RegisterPlayerSquad(0, new StringName("alpha")),
			"Zero player ID was accepted.");
		Assert(!aggregator.RegisterPlayerSquad(-2, new StringName("alpha")),
			"Negative player ID was accepted.");
		Assert(rejected == 2, $"Expected two rejection signals, got {rejected}.");
	}

	private void TestSquadPlayerCount()
	{
		P2PSquadHostAggregator aggregator = CreateSquadAggregator();
		Assert(aggregator.PlayerCount == 1, "Host was not counted initially.");
		Assert(aggregator.RegisterPlayerSquad(2, new StringName("alpha")), "Client registration failed.");
		Assert(aggregator.RegisterPlayerSquad(1, new StringName("alpha")), "Host squad registration failed.");
		Assert(aggregator.PlayerCount == 2, $"Expected host plus client, got {aggregator.PlayerCount}.");
	}

	private void TestSquadDistinctCount()
	{
		P2PSquadHostAggregator aggregator = CreateSquadAggregator();
		aggregator.RegisterPlayerSquad(1, new StringName("alpha"));
		aggregator.RegisterPlayerSquad(2, new StringName("alpha"));
		aggregator.RegisterPlayerSquad(3, new StringName("bravo"));
		Assert(aggregator.SquadCount == 2, $"Expected two squads, got {aggregator.SquadCount}.");
	}

	private void TestSquadReassignment()
	{
		P2PSquadHostAggregator aggregator = CreateSquadAggregator();
		aggregator.RegisterPlayerSquad(2, new StringName("alpha"));
		aggregator.RegisterPlayerSquad(3, new StringName("alpha"));
		aggregator.RegisterPlayerSquad(3, new StringName("bravo"));
		Assert(aggregator.SquadCount == 2, "Reassignment did not update the distinct squad count.");
		Assert(aggregator.PlayerCount == 3, "Reassignment changed participant count.");
	}

	private void TestSquadUnregister()
	{
		P2PSquadHostAggregator aggregator = CreateSquadAggregator();
		aggregator.RegisterPlayerSquad(2, new StringName("alpha"));
		Assert(aggregator.UnregisterPlayerSquad(2), "Registered client did not unregister.");
		Assert(aggregator.PlayerCount == 1, "Host count changed after client removal.");
		Assert(aggregator.SquadCount == 0, "Empty squad remained counted.");
	}

	private void TestSquadCapacity()
	{
		P2PSquadHostAggregator aggregator = CreateSquadAggregator();
		aggregator.MaximumClients = 1;
		int rejected = 0;
		aggregator.SquadRegistrationRejected += (_, _, _) => rejected++;
		Assert(aggregator.RegisterPlayerSquad(2, new StringName("alpha")), "First client was rejected.");
		Assert(!aggregator.RegisterPlayerSquad(3, new StringName("bravo")), "Excess client was accepted.");
		Assert(aggregator.PlayerCount == 2 && rejected == 1, "Capacity or rejection count is incorrect.");
	}

	private void TestNarrativeExplicitRegistration()
	{
		ArTonelicoNarrativeDirector director = CreateNarrativeDirector();
		int rejected = 0;
		director.NarrativeActionRejected += (_, _) => rejected++;
		Assert(!director.Start(new StringName("opening")), "Unregistered node started.");
		Assert(rejected == 1, "Missing start did not emit a rejection.");
	}

	private void TestNarrativeDuplicateNode()
	{
		ArTonelicoNarrativeDirector director = CreateNarrativeDirector();
		NarrativeNode first = new(new StringName("opening"), new StringName("emotion"));
		Assert(director.RegisterNode(first), "First node registration failed.");
		int rejected = 0;
		director.NarrativeActionRejected += (_, _) => rejected++;
		Assert(!director.RegisterNode(new NarrativeNode(first.Id, first.Layer)), "Duplicate node was accepted.");
		Assert(rejected == 1, "Duplicate node did not emit a rejection.");
	}

	private void TestNarrativeIncompleteChoice()
	{
		ArTonelicoNarrativeDirector director = CreateNarrativeDirector();
		NarrativeNode node = new(new StringName("opening"), new StringName("emotion"));
		node.Choices.Add(new StringName("stay"));
		int rejected = 0;
		director.NarrativeActionRejected += (_, _) => rejected++;
		Assert(!director.RegisterNode(node), "Choice without transition/delta was accepted.");
		Assert(director.RegisteredNodeCount == 0 && rejected == 1,
			"Invalid node was stored or rejection was not signaled.");
	}

	private void TestNarrativeStartSignals()
	{
		ArTonelicoNarrativeDirector director = CreateNarrativeDirector();
		NarrativeNode node = new(new StringName("opening"), new StringName("emotion"));
		director.RegisterNode(node);
		StringName changedId = new();
		StringName changedLayer = new();
		director.NodeChanged += (id, layer) => (changedId, changedLayer) = (id, layer);
		Assert(director.Start(node.Id), "Registered node did not start.");
		Assert(changedId == node.Id && changedLayer == node.Layer,
			"Node/layer change signal was incorrect.");
	}

	private void TestNarrativeDecisionHistory()
	{
		ArTonelicoNarrativeDirector director = CreateNarrativeDirector();
		(NarrativeNode source, NarrativeNode target) = RegisterNarrativeChoice(director, "accept", 10.0f);
		director.Start(source.Id);
		int decisions = 0;
		director.DecisionRecorded += (_, _, _) => decisions++;
		Assert(director.Choose(new StringName("accept")), "Available choice was rejected.");
		Assert(director.DecisionHistory.Count == 1 &&
			director.DecisionHistory[0] == new StringName("accept"), "Choice was not recorded.");
		Assert(director.CurrentNodeId == target.Id && decisions == 1,
			"Choice transition or signal did not occur.");
	}

	private void TestNarrativeResonanceClamp()
	{
		ArTonelicoNarrativeDirector positiveDirector = CreateNarrativeDirector();
		(NarrativeNode positiveSource, _) = RegisterNarrativeChoice(positiveDirector, "increase", 100.0f);
		positiveDirector.SetResonance(95.0f);
		positiveDirector.Start(positiveSource.Id);
		int positiveSignals = 0;
		positiveDirector.ResonanceChanged += (_, _) => positiveSignals++;
		Assert(positiveDirector.Choose(new StringName("increase")), "Positive choice failed.");
		Assert(positiveDirector.Resonance == 100.0f && positiveSignals == 1,
			"Upper resonance bound was not clamped and signaled.");

		ArTonelicoNarrativeDirector negativeDirector = CreateNarrativeDirector();
		(NarrativeNode negativeSource, _) = RegisterNarrativeChoice(negativeDirector, "decrease", -100.0f);
		negativeDirector.SetResonance(5.0f);
		negativeDirector.Start(negativeSource.Id);
		Assert(negativeDirector.Choose(new StringName("decrease")), "Negative choice failed.");
		Assert(negativeDirector.Resonance == 0.0f, "Lower resonance bound was not clamped.");
	}

	private (NarrativeNode Source, NarrativeNode Target) RegisterNarrativeChoice(
		ArTonelicoNarrativeDirector director,
		string choiceId,
		float resonanceDelta)
	{
		NarrativeNode source = new(new StringName("source"), new StringName("emotion"));
		NarrativeNode target = new(new StringName("target"), new StringName("memory"));
		StringName choice = new(choiceId);
		source.Choices.Add(choice);
		source.Transitions[choice] = target.Id;
		source.ResonanceDeltas[choice] = resonanceDelta;
		Assert(director.RegisterNode(source), "Source node registration failed.");
		Assert(director.RegisterNode(target), "Target node registration failed.");
		return (source, target);
	}

	private HardCorpsActionController CreateHardCorpsController()
	{
		HardCorpsActionController controller = new();
		AddChild(controller);
		return controller;
	}

	private DimensionalBiomeRegistry CreateBiomeRegistry()
	{
		DimensionalBiomeRegistry registry = new();
		AddChild(registry);
		return registry;
	}

	private P2PSquadHostAggregator CreateSquadAggregator()
	{
		P2PSquadHostAggregator aggregator = new();
		AddChild(aggregator);
		return aggregator;
	}

	private ArTonelicoNarrativeDirector CreateNarrativeDirector()
	{
		ArTonelicoNarrativeDirector director = new();
		AddChild(director);
		return director;
	}

	private static void AddUniqueDirection(List<Vector2> directions, Vector2 candidate)
	{
		foreach (Vector2 direction in directions)
		{
			if (direction.IsEqualApprox(candidate))
			{
				return;
			}
		}

		directions.Add(candidate);
	}

	private void RunTest(string name, Action test)
	{
		_tests++;
		try
		{
			test();
			GD.Print($"PASS: {name}");
		}
		catch (Exception exception)
		{
			_failures++;
			GD.PushError($"FAIL: {name}: {exception.Message}");
		}
	}

	private static void Assert(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException(message);
		}
	}
}