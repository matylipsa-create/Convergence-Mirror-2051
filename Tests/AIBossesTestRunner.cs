using Godot;
using System;
using System.Text.Json;
using ConquerOfDarkness.AI;
using ConquerOfDarkness.Bosses;
using ConquerOfDarkness.Combat;
using ConquerOfDarkness.Data;

namespace Sinerys.Vision.Tests;

public partial class AIBossesTestRunner : Node
{
    private int _passed;
    private int _failed;

    public override void _Ready()
    {
        GD.Print("=== AI & BOSSES TESTS ===");
        RunTest("Jinete detects camper after threshold", TestJineteAntiCamper);
        RunTest("True Reversor enters phase at threshold", TestReversorEnraged);
        RunTest("True Reversor grab cadence is configurable", TestReversorGrabCadence);
        RunTest("Ommnios advances through four acts", TestOmniosActs);
        RunTest("Evoked Mirror consumes Hatred", TestEvokedMirror);
        RunTest("Character morph clones corrupted Reverso", TestMorphCloning);
        RunTest("Character morph JSON round-trip", TestMorphSerialization);
        GD.Print($"=== RESULT: {_passed} passed / {_failed} failed ===");
        GetTree().Quit(_failed == 0 ? 0 : 1);
    }

    private void TestJineteAntiCamper()
    {
        JineteDirectorAI director = new() { RandomSeed = 42 };
        FakeJineteTarget target = new();
        AddChild(director);
        AddChild(target);
        try
        {
            const string loadout = "{\"player_id\":\"test-player\",\"exo_type\":\"Light\"}";
            Assert(director.RegisterTarget(target, loadout), "Target registration failed.");
            int flankCount = 0;
            target.FlankTriggered += _ => flankCount++;
            director.StartDirector(Vector3.Zero);
            director._Process(7.9);
            Assert(flankCount == 0, "Camper was flagged before 8 seconds.");
            director._Process(0.2);
            Assert(flankCount == 1, "Camper did not trigger one flank wave.");
            Assert(director.SelectInitialAggroTarget(new[] { target }) == target,
                "Initial aggro target selection failed.");
        }
        finally
        {
            director.Free();
            target.Free();
        }
    }

    private void TestReversorEnraged()
    {
        TrueReversorMirrorController boss = new();
        AddChild(boss);
        try
        {
            boss.TakeDamage(boss.MaxHealth * 0.80f);
            Assert(boss.IsEnraged, "Reversor did not enter the phase at 25% health.");
            Assert(Mathf.IsEqualApprox(boss.HealthPercentage, 0.20f), "Unexpected Reversor health.");
        }
        finally
        {
            boss.Free();
        }
    }

    private void TestReversorGrabCadence()
    {
        TrueReversorMirrorController boss = new() { AttacksBetweenGrabs = 2 };
        AddChild(boss);
        try
        {
            int grabCount = 0;
            boss.AttackRequested += (kind, _) =>
            {
                if (kind == ReversorAttackKind.DestructiveGrab)
                {
                    grabCount++;
                }
            };

            boss.TakeDamage(boss.MaxHealth * 0.80f);
            boss._PhysicsProcess(0.8);
            boss._PhysicsProcess(0.8);
            Assert(grabCount == 1, "Configured grab cadence did not trigger on the second attack.");
        }
        finally
        {
            boss.Free();
        }
    }

    private void TestOmniosActs()
    {
        OmniosFinalBossController boss = new();
        AddChild(boss);
        try
        {
            Assert(boss.CurrentAct == OmniosFinalBossController.Act.One, "Ommnios did not start at Act One.");
            boss.TakeDamage(boss.MaxHealth * 0.80f);
            Assert(boss.CurrentAct == OmniosFinalBossController.Act.Four, "Large damage did not cross act thresholds.");
            Assert(!boss.AdvanceAct(), "Ommnios advanced beyond Act Four.");
        }
        finally
        {
            boss.Free();
        }
    }

    private void TestEvokedMirror()
    {
        EvokedMirrorPowerModule module = new();
        AddChild(module);
        try
        {
            Assert(module.Activate(), "Activation failed with available Hatred.");
            Assert(module.IsActive, "Module is not active.");
            module._PhysicsProcess(1.0);
            Assert(Mathf.IsEqualApprox(module.CurrentHatred, 90.0f), "Hatred cost was not applied.");
            Assert(Mathf.IsEqualApprox(module.CurrentDamageMultiplier, 3.0f), "Damage multiplier is wrong.");
        }
        finally
        {
            module.Free();
        }
    }

    private static void TestMorphCloning()
    {
        CharacterMorphData morph = new();
        morph.BlendShapes["JawWidth"] = 1.0f;
        morph.BlendShapes["Cheek"] = 0.5f;
        CharacterMorphData corrupted = morph.GenerateReversorCorruptedCopy();
        Assert(Mathf.IsEqualApprox(corrupted.BlendShapes["JawWidth"], 1.2f), "Jaw morph was not corrupted.");
        Assert(Mathf.IsEqualApprox(corrupted.BlendShapes["Cheek"], 0.6f), "Cheek morph was not corrupted.");
        Assert(!ReferenceEquals(morph.BlendShapes, corrupted.BlendShapes), "Morph dictionary was not cloned.");
    }

    private static void TestMorphSerialization()
    {
        CharacterMorphData morph = new();
        morph.BlendShapes["JawWidth"] = 1.5f;
        string json = morph.Serialize();
        CharacterMorphData restored = CharacterMorphData.Deserialize(json)
            ?? throw new InvalidOperationException("Morph deserialization returned null.");
        Assert(Mathf.IsEqualApprox(restored.BlendShapes["JawWidth"], 1.5f), "Morph JSON round-trip failed.");
    }

    private void RunTest(string name, Action test)
    {
        try
        {
            test();
            _passed++;
            GD.Print($"[PASS] {name}");
        }
        catch (Exception exception)
        {
            _failed++;
            GD.PushError($"[FAIL] {name}: {exception.Message}");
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

internal partial class FakeJineteTarget : Node3D, IJineteTarget
{
    public event Action<Vector3>? FlankTriggered;

    public string PlayerId => "test-player";
    public Vector3 LookDirection => Vector3.Forward;
    public bool IsInCover => true;
    public bool IsCrouched => false;
    public bool IsSliding => false;
    public ExoType EquippedExoType => ExoType.Light;
    public int CurrentKills => 1;
    public bool IsInsideAegisMecha => false;

    public void OnAntiCamperFlankTriggered(Vector3 spawnPoint) => FlankTriggered?.Invoke(spawnPoint);
}
