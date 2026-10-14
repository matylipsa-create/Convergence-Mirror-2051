using System;
using Godot;
using Sinerys.Combat;

namespace ConquerOfDarkness.Tests;

public partial class ReversoCombatTestRunner : Node
{
    private int _failures;
    private int _cases;

    public override void _Ready()
    {
        RunTest("Named Reverso attacks", TestAttackNames);
        RunTest("Point Zero charge clamps and collapses once", TestPointZeroCharge);
        RunTest("Point Zero rejects invalid charge", TestInvalidPointZeroCharge);
        RunTest("Reverso dialogue is authored", TestDialogue);

        GD.Print(
            $"Reverso combat tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases={_cases}.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestAttackNames()
    {
        Assert(ReversoAI.DisplayName == "EL REVERSO // LA AGUJA ROTA", "Enemy display name changed.");
        Assert(
            ReversoAI.GetAttackName(ReversoAttack.CrimsonNeedle) == ReversoAI.CrimsonNeedleName,
            "Crimson Needle attack name changed.");
        Assert(
            ReversoAI.GetAttackName(ReversoAttack.EchoBite) == ReversoAI.EchoBiteName,
            "Echo Bite attack name changed.");
        Assert(
            ReversoAI.GetAttackName(ReversoAttack.PointZeroCollapse) == ReversoAI.PointZeroCollapseName,
            "Point Zero attack name changed.");
    }

    private void TestPointZeroCharge()
    {
        ReversoAI reverso = CreateReverso();
        int collapseSignals = 0;
        reverso.PointZeroCollapseStarted += () => collapseSignals++;
        reverso.AdvancePointZero(60.0f);
        Assert(Mathf.IsEqualApprox(reverso.PointZeroCharge, 60.0f), "Point Zero charge did not advance.");
        reverso.AdvancePointZero(100.0f);
        reverso.AdvancePointZero(10.0f);
        Assert(Mathf.IsEqualApprox(reverso.PointZeroCharge, 100.0f), "Point Zero charge did not clamp.");
        Assert(reverso.CollapseTriggered, "Point Zero collapse was not marked pending.");
        Assert(collapseSignals == 1, "Point Zero collapse signal was not emitted exactly once.");
        reverso.Free();
    }

    private void TestInvalidPointZeroCharge()
    {
        ReversoAI reverso = CreateReverso();
        AssertThrows<ArgumentOutOfRangeException>(() => reverso.AdvancePointZero(-1.0f));
        AssertThrows<ArgumentOutOfRangeException>(() => reverso.AdvancePointZero(float.NaN));
        reverso.Free();
    }

    private void TestDialogue()
    {
        ReversoAI reverso = CreateReverso();
        string line = reverso.SpeakRandom();
        Assert(!string.IsNullOrWhiteSpace(line), "Reverso returned an empty dialogue line.");
        reverso.Free();
    }

    private ReversoAI CreateReverso()
    {
        ReversoAI reverso = new()
        {
            Name = "ReversoTestSubject",
            NameplatePath = new NodePath(),
            TelegraphLightPath = new NodePath()
        };
        AddChild(reverso);
        return reverso;
    }

    private void RunTest(string name, Action test)
    {
        _cases++;
        try
        {
            test();
            GD.Print($"[PASS] {name}");
        }
        catch (Exception exception)
        {
            _failures++;
            GD.PushError($"[FAIL] {name}: {exception.Message}");
        }
    }

    private void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private void AssertThrows<TException>(Action action) where TException : Exception
    {
        try
        {
            action();
        }
        catch (TException)
        {
            return;
        }

        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }
}
