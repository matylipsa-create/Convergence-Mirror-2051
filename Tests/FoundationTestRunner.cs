using System;
using System.Text.Json;
using ConquerOfDarkness.Core;
using ConquerOfDarkness.Data;
using Godot;

namespace ConquerOfDarkness.Tests;

public partial class FoundationTestRunner : Node
{
    private int _failures;

    public override void _Ready()
    {
        GD.Print("=== FOUNDATION TESTS ===");
        RunTest("EventBus singleton and event delivery", TestEventBus);
        RunTest("Player progress JSON round trip", TestPlayerProgressRoundTrip);
        RunTest("Player progress rejects invalid data", TestPlayerProgressValidation);
        RunTest("Earth 2051 lore JSON and lookup", TestLoreDatabase);
        GD.Print($"Foundation tests: {4 - _failures}/4 passed.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestEventBus()
    {
        EventBus bus = EventBus.Instance;
        bool receivedExpectedGambit = false;
        void OnGambitExecuted(string gambitName) =>
            receivedExpectedGambit = gambitName == "foundation_test";

        bus.OnGambitExecuted += OnGambitExecuted;
        try
        {
            bus.EmitGambitExecuted("foundation_test");
        }
        finally
        {
            bus.OnGambitExecuted -= OnGambitExecuted;
        }

        Assert(receivedExpectedGambit, "EventBus did not deliver the gambit event.");
    }

    private static void TestPlayerProgressRoundTrip()
    {
        var source = new PlayerProgressData
        {
            RunCount = 5,
            SystemGlitchLevel = 42,
            MutagenType = MutagenType.AegisAiOverclock,
            UnlockedAegisModules = { "Dash", "Shield" },
            ParadoxEchoes = { ["Geneva"] = 7, ["Eurasia"] = 3 }
        };

        string json = source.Serialize();
        DeserializationResult<PlayerProgressData> deserializeResult = PlayerProgressData.TryDeserialize(json);
        if (!deserializeResult.Success)
        {
            throw new InvalidOperationException(
                $"Player progress JSON did not deserialize: {deserializeResult.ErrorMessage}");
        }

        PlayerProgressData restored = deserializeResult.Data
            ?? throw new InvalidOperationException("Player progress deserialization returned no data.");

        Assert(json.Contains("\"mutagenType\": \"aegisAiOverclock\"", StringComparison.Ordinal),
            "Mutagen type was not written as a stable JSON string.");
        Assert(restored.RunCount == 5, "Run count did not round-trip.");
        Assert(restored.SystemGlitchLevel == 42, "System glitch level did not round-trip.");
        Assert(restored.MutagenType == MutagenType.AegisAiOverclock, "Mutagen type did not round-trip.");
        Assert(restored.UnlockedAegisModules.Count == 2, "Unlocked modules did not round-trip.");
        Assert(restored.ParadoxEchoes["Geneva"] == 7, "Paradox echoes did not round-trip.");
    }

    private static void TestPlayerProgressValidation()
    {
        AssertThrows<ArgumentOutOfRangeException>(
            () => new PlayerProgressData { SystemGlitchLevel = 101 }.Serialize(),
            "Out-of-range system glitch level was accepted.");
        DeserializationResult<PlayerProgressData> result = PlayerProgressData.TryDeserialize("{");
        Assert(!result.Success, "Malformed player progress JSON was accepted.");
    }

    private static void TestLoreDatabase()
    {
        var source = new Earth2051LoreDatabase { DegradationLevel = 75 };
        Earth2051LoreDatabase restored = Earth2051LoreDatabase.Deserialize(source.Serialize());

        Assert(restored.DegradationLevel == 75, "Lore degradation did not round-trip.");
        Assert(restored.ContainsAnomaly("fisión bio-nuclear"), "Lore anomaly lookup failed.");
        Assert(!restored.ContainsAnomaly("unknown"), "Lore lookup matched an unknown anomaly.");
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
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertThrows<TException>(Action action, string message)
        where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException(message);
    }
}
