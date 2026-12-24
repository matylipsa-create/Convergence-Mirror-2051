using System;
using ConquerOfDarkness.Contracts;
using Godot;

namespace ConquerOfDarkness.Tests;

public partial class BooleanAtlasTestRunner : Node
{
	private int _failures;

	public override void _Ready()
	{
		RunTest("critical latch hysteresis", TestHysteresis);
		RunTest("encounter reset clears only encounter latches", TestEncounterReset);
		RunTest("presentation reset preserves persistent latch", TestPersistentReset);
		GetTree().Quit(_failures == 0 ? 0 : 1);
	}

	private static void TestHysteresis()
	{
		const byte flag = BooleanAtlasMasks.HpCritLatch;
		uint word = BooleanAtlasMasks.WithHysteresis(0, flag, 0.24f, 0.25f, 0.35f);
		Assert(BooleanAtlasMasks.IsSet(word, flag), "SET threshold did not latch HP critical.");

		word = BooleanAtlasMasks.WithHysteresis(word, flag, 0.30f, 0.25f, 0.35f);
		Assert(BooleanAtlasMasks.IsSet(word, flag), "Latch cleared inside the hysteresis band.");

		word = BooleanAtlasMasks.WithHysteresis(word, flag, 0.35f, 0.25f, 0.35f);
		Assert(!BooleanAtlasMasks.IsSet(word, flag), "Latch did not RESET at the upper threshold.");
	}

	private static void TestEncounterReset()
	{
		const uint word = 0x1234ABFFu;
		uint reset = BooleanAtlasMasks.ClearEncounterLatches(word);

		Assert(
			(reset & BooleanAtlasMasks.EncounterLatchMask) == 0,
			"Encounter latches remained set after encounter close.");
		Assert(
			(reset & BooleanAtlasMasks.PersistentMetaMask) ==
			(word & BooleanAtlasMasks.PersistentMetaMask),
			"Encounter reset changed the persistent latch.");
		Assert(
			(reset & BooleanAtlasMasks.CycleMetaMask) ==
			(word & BooleanAtlasMasks.CycleMetaMask),
			"Encounter reset changed cycle-scoped metadata.");
		Assert((reset & 0xFFFFFF00u) == (word & 0xFFFFFF00u), "Encounter reset changed identity lanes.");
	}

	private static void TestPersistentReset()
	{
		const uint word = 0x1234ABFFu;
		uint reset = BooleanAtlasMasks.ResetPresentationWord(word);

		Assert(
			reset == BooleanAtlasMasks.PersistentMetaMask,
			"Presentation reset did not preserve only persistent meta flags.");
		Assert(
			(reset & BooleanAtlasMasks.PersistentMetaMask) ==
			(word & BooleanAtlasMasks.PersistentMetaMask),
			"Presentation reset changed the persistent latch.");
	}

	private void RunTest(string name, Action test)
	{
		try
		{
			test();
			GD.Print($"[PASS] {name}");
		}
		catch (Exception exception)
		{
			_failures++;
			GD.PushError($"[FAIL] {name}: {exception}");
		}
	}

	private static void Assert(bool condition, string message)
	{
		if (!condition)
			throw new InvalidOperationException(message);
	}
}
