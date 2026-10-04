using System;
using Godot;

namespace ConquerOfDarkness;

public partial class CombatDamageTestRunner : Node
{
    private int _failures;

    public override void _Ready()
    {
        RunTest("Mobile attack deals exact damage at 2 units", TestMobileAttackInRange);
        RunTest("Enemy attack deals no damage at 10 units", TestEnemyAttackOutOfRange);
        RunTest("Colossal sphere damages all three players in range", TestColossalAreaAttack);
        RunTest("Weak-point damage uses the highest multiplier", TestWeakPointMultipliers);
        RunTest("Player death signal is emitted only once", TestPlayerDiesOnce);

        GD.Print($"Combat damage tests: {5 - _failures}/5 passed.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestMobileAttackInRange()
    {
        MobileEntityController attacker = new();
        PlayerController player = CreatePlayer(new Vector3(0.0f, 0.0f, 2.0f));
        AddChild(attacker);
        attacker.EmitSignal(MobileEntityController.SignalName.AttackRequested, player);
        AssertEqual(90.0f, player.Health, "Player health after a 10-damage attack");
    }

    private void TestEnemyAttackOutOfRange()
    {
        EnemyController attacker = new();
        PlayerController player = CreatePlayer(new Vector3(0.0f, 0.0f, 10.0f));
        AddChild(attacker);
        attacker.EmitSignal(EnemyController.SignalName.AttackRequested, player);
        AssertEqual(100.0f, player.Health, "Player health outside the attack range");
    }

    private void TestColossalAreaAttack()
    {
        ColossalEntity boss = new();
        AddChild(boss);
        PlayerController[] players =
        {
            CreatePlayer(new Vector3(2.0f, 0.0f, 0.0f)),
            CreatePlayer(new Vector3(8.0f, 0.0f, 0.0f)),
            CreatePlayer(new Vector3(19.0f, 0.0f, 0.0f))
        };

        boss.EmitSignal(ColossalEntity.SignalName.AttackRequested, players[0]);
        foreach (PlayerController player in players)
        {
            AssertEqual(80.0f, player.Health, "Player health after the colossal area attack");
        }
    }

    private void TestWeakPointMultipliers()
    {
        ColossalEntity boss = new();
        ColossalWeakPoint core = new() { Name = "CoreWeakPoint" };
        ColossalWeakPoint joint = new() { Name = "JointWeakPoint" };
        boss.WeakPointMultipliers[new StringName("CoreWeakPoint")] = 2.0f;
        boss.WeakPointMultipliers[new StringName("JointWeakPoint")] = 1.5f;
        boss.AddChild(core);
        boss.AddChild(joint);
        AddChild(boss);

        core.ApplyDamage(10.0f);
        AssertEqual(80.0f, boss.Health, "Boss health after a 2x weak-point hit");

        Godot.Collections.Array<ColossalWeakPoint> weakPoints = new() { core, joint };
        boss.ApplyWeakPointDamage(weakPoints, 10.0f);
        AssertEqual(60.0f, boss.Health, "Boss health after a multi-weak-point hit");
    }

    private void TestPlayerDiesOnce()
    {
        PlayerController player = CreatePlayer(Vector3.Zero, 20.0f);
        int deathSignals = 0;
        player.Died += () => deathSignals++;

        player.ApplyDamage(20.0f);
        player.ApplyDamage(5.0f);

        AssertEqual(1, deathSignals, "Death signal count");
        AssertEqual(0.0f, player.Health, "Player health after lethal damage");
        if (!player.IsDead)
        {
            throw new InvalidOperationException("Player did not enter the dead state.");
        }
    }

    private PlayerController CreatePlayer(Vector3 position, float maxHealth = 100.0f)
    {
        PlayerController player = new() { MaxHealth = maxHealth, Position = position };
        AddChild(player);
        return player;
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

    private static void AssertEqual(float expected, float actual, string description)
    {
        if (!Mathf.IsEqualApprox(expected, actual))
        {
            throw new InvalidOperationException(
                $"{description}: expected {expected}, got {actual}.");
        }
    }

    private static void AssertEqual(int expected, int actual, string description)
    {
        if (actual != expected)
        {
            throw new InvalidOperationException(
                $"{description}: expected {expected}, got {actual}.");
        }
    }
}
