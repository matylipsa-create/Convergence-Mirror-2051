using System;
using System.Collections.Generic;
using Godot;
using Sinerys.Systems;

namespace ConquerOfDarkness;

public partial class TacticalAITestRunner : Node
{
	private int _failures;

	public override void _Ready()
	{
		RunTest("Swipe cardinal directions map to four commands", TestSwipeDirections);
		RunTest("Q/E/R/F map to four commands", TestKeyboardCommands);
		RunTest("Swipe shorter than 50 pixels is ignored", TestShortSwipe);
		RunTest("Slicing uses four angles and flankers move asynchronously", TestSlicingAndFlanking);
		RunTest("Bounding overwatch alternates cover and advance", TestBoundingOverwatch);

		GD.Print($"Tactical input/AI tests: {5 - _failures}/5 passed.");
		GetTree().Quit(_failures == 0 ? 0 : 1);
	}

	private void TestSwipeDirections()
	{
		InputManager input = new();
		AddChild(input);
		List<string> commands = new();
		input.TacticalCommandIssued += commands.Add;

		SimulateSwipe(input, Vector2.Right * 100.0f);
		SimulateSwipe(input, Vector2.Down * 100.0f);
		SimulateSwipe(input, Vector2.Up * 100.0f);
		SimulateSwipe(input, Vector2.Left * 100.0f);

		AssertSequence(commands, "Atacar", "Items", "Curar", "Defensa");
		input.QueueFree();
	}

	private void TestKeyboardCommands()
	{
		InputManager input = new();
		AddChild(input);
		List<string> commands = new();
		input.TacticalCommandIssued += commands.Add;

		input._Input(CreateKeyEvent(Key.Q));
		input._Input(CreateKeyEvent(Key.E));
		input._Input(CreateKeyEvent(Key.R));
		input._Input(CreateKeyEvent(Key.F));

		AssertSequence(commands, "Atacar", "Defensa", "Curar", "Items");
		input.QueueFree();
	}

	private void TestShortSwipe()
	{
		InputManager input = new();
		AddChild(input);
		int commandCount = 0;
		input.TacticalCommandIssued += _ => commandCount++;

		SimulateSwipe(input, Vector2.Right * 49.0f);

		Assert(commandCount == 0, $"Expected no command, got {commandCount}.");
		input.QueueFree();
	}

	private void TestSlicingAndFlanking()
	{
		TimeManager timeManager = GetNode<TimeManager>("/root/TimeManager");
		TacticalAI ai = new() { ActionIntervalTicks = 1 };
		AddChild(ai);
		Node3D pointMan = new();
		AddChild(pointMan);
		List<int> sliceAngles = new();
		List<Node3D> flankersOrdered = new();
		int suppressionOrders = 0;
		ai.MovementOrderIssued += (unit, _, step) =>
		{
			if (unit == pointMan)
			{
				sliceAngles.Add(step);
			}
			else
			{
				flankersOrdered.Add(unit);
			}
		};
		ai.SuppressionOrderIssued += (_, _) => suppressionOrders++;

		ai.StartSlicingThePie(pointMan, Vector3.Zero, Vector3.Forward);
		AdvanceOneTacticalTick(timeManager, ai);
		AdvanceOneTacticalTick(timeManager, ai);
		AdvanceOneTacticalTick(timeManager, ai);
		AdvanceOneTacticalTick(timeManager, ai);
		AssertSequence(sliceAngles, 15, 30, 45, 60);

		Node3D suppressor = new();
		Node3D firstFlanker = new();
		Node3D secondFlanker = new();
		AddChild(suppressor);
		AddChild(firstFlanker);
		AddChild(secondFlanker);
		ai.StartAsynchronousFlank(
			suppressor,
			firstFlanker,
			secondFlanker,
			new Vector3(10.0f, 0.0f, 0.0f),
			Vector3.Forward);
		AdvanceOneTacticalTick(timeManager, ai);
		AdvanceOneTacticalTick(timeManager, ai);

		Assert(flankersOrdered.Count == 2, "Both flankers did not receive movement orders.");
		Assert(flankersOrdered[0] == firstFlanker, "The first flanker did not move first.");
		Assert(flankersOrdered[1] == secondFlanker, "The second flanker did not move second.");
		Assert(suppressionOrders >= 3, "The frontal suppressor did not receive suppression orders.");
		ai.QueueFree();
	}

	private void TestBoundingOverwatch()
	{
		TimeManager timeManager = GetNode<TimeManager>("/root/TimeManager");
		TacticalAI ai = new() { ActionIntervalTicks = 1 };
		AddChild(ai);
		Node3D firstUnit = new();
		Node3D secondUnit = new();
		AddChild(firstUnit);
		AddChild(secondUnit);
		List<(Node3D Unit, string Role)> roles = new();
		List<Node3D> advancingUnits = new();
		ai.RoleAssigned += (unit, role) => roles.Add((unit, role));
		ai.MovementOrderIssued += (unit, _, _) => advancingUnits.Add(unit);

		ai.StartBoundingOverwatch(
			firstUnit,
			secondUnit,
			Vector3.Forward,
			new Vector3(0.0f, 0.0f, -10.0f));
		AdvanceOneTacticalTick(timeManager, ai);

		Assert(roles.Count >= 4, "Overwatch roles were not alternated.");
		Assert(roles[^2].Unit == secondUnit && roles[^2].Role == "Cubrir",
			"The second unit did not take cover on the second bound.");
		Assert(roles[^1].Unit == firstUnit && roles[^1].Role == "Avanzar",
			"The first unit did not advance on the second bound.");
		Assert(advancingUnits.Count == 2, "Expected one movement order for each bound.");
		Assert(advancingUnits[0] == secondUnit && advancingUnits[1] == firstUnit,
			"The two units did not alternate advancement.");
		ai.QueueFree();
	}

	private static void SimulateSwipe(InputManager input, Vector2 delta)
	{
		input._Input(new InputEventScreenTouch { Pressed = true, Position = Vector2.Zero });
		input._Input(new InputEventScreenTouch { Pressed = false, Position = delta });
	}

	private static InputEventKey CreateKeyEvent(Key keycode)
	{
		return new InputEventKey { Pressed = true, Echo = false, Keycode = keycode };
	}

	private static void AdvanceOneTacticalTick(TimeManager timeManager, TacticalAI ai)
	{
		timeManager._PhysicsProcess(1.0 / 60.0);
		ai._PhysicsProcess(1.0 / 60.0);
	}

	private static void AssertSequence(List<string> actual, params string[] expected)
	{
		Assert(actual.Count == expected.Length, $"Expected {expected.Length} commands, got {actual.Count}.");
		for (int index = 0; index < expected.Length; index++)
		{
			Assert(actual[index] == expected[index],
				$"Command {index}: expected {expected[index]}, got {actual[index]}.");
		}
	}

	private static void AssertSequence(List<int> actual, params int[] expected)
	{
		Assert(actual.Count == expected.Length, $"Expected {expected.Length} slice steps, got {actual.Count}.");
		for (int index = 0; index < expected.Length; index++)
		{
			Assert(actual[index] == expected[index],
				$"Slice step {index}: expected {expected[index]}, got {actual[index]}.");
		}
	}

	private void RunTest(string name, Action test)
	{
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
