using Godot;

namespace ConquerOfDarkness;

public partial class EnemyFactoryTestRunner : Node
{
    private int _failures;

    public override void _Ready()
    {
        var factory = new EnemyFactory();
        Assert(factory.LoadCatalog() == 26, "The factory did not load all 19 enemies and seven bosses.");
        string[] expectedBosses =
        {
            "boss_nightmare",
            "boss_breeder",
            "boss_reaper",
            "boss_nigredo",
            "boss_omnios",
            "boss_bringer_of_chaos",
            "boss_aegis_prime"
        };
        foreach (string bossId in expectedBosses)
            Assert(factory.GetData(bossId) is not null, $"Boss profile '{bossId}' was not loaded.");

        int createdCount = 0;
        foreach (string enemyId in factory.EnemyIds)
        {
            EnemyController? created = factory.Create(enemyId);
            Assert(created is not null, $"Enemy profile '{enemyId}' could not be created.");
            if (created is null)
                continue;

            Assert(created.GetEnemyId() == enemyId, $"Created profile ID mismatch for '{enemyId}'.");
            Assert(created.GetNodeOrNull<MovementComponent>("MovementComponent") is not null,
                $"Enemy profile '{enemyId}' did not receive its movement component.");
            created.Free();
            createdCount++;
        }
        Assert(createdCount == 26, "Not all 26 catalog entries were creatable.");

        EnemyData? nightmareProfile = factory.GetData("boss_nightmare");
        Assert(nightmareProfile?.BossMechanic == "rapid_area_burst",
            "Nightmare's mechanic metadata was not loaded from the boss roster.");
        Assert(nightmareProfile?.Blood == "#A31F3A",
            "Nightmare's color profile was not loaded from the boss roster.");

        ShaderMaterial? toonMaterial = GD.Load<ShaderMaterial>(
            "res://Assets/Materials/ToonMaterial.tres");
        Assert(toonMaterial is not null, "The procedural enemy test could not load the Toon material.");
        if (toonMaterial is not null)
        {
            AssertProceduralVisual(factory.GetData("predator_basic"), toonMaterial, "horde", 5);
            AssertProceduralVisual(factory.GetData("elite_enforcer"), toonMaterial, "elite", 7);
            AssertProceduralVisual(factory.GetData("boss_nightmare"), toonMaterial, "colossus", 7);
        }

        EnemyController? scorpion = factory.Create("giant_scorpion");
        Assert(scorpion is not null, "The giant scorpion could not be created.");
        IKSettings? scorpionIk = factory.GetData("giant_scorpion")?.IK;
        Assert(scorpionIk?.Segments == 8, "The scorpion IK metadata did not load from JSON.");
        if (scorpion is not null)
        {
            Assert(scorpion.GetEnemyId() == "giant_scorpion", "The scorpion ID was not configured.");
            Assert(Mathf.IsEqualApprox(scorpion.MaxHealth, 130.0f), "The scorpion health was not configured.");
            Assert(Mathf.IsEqualApprox(scorpion.AttackDamage, 22.0f), "The scorpion damage was not configured.");
            Assert(scorpion.MoveSpeed is >= 2.0f and <= 5.5f,
                "The scorpion's ABERRANT movement speed was outside its configured random range.");
            IKChain? chain = scorpion.GetNodeOrNull<IKChain>("tail_0");
            Assert(chain is not null, "The scorpion IK chain was not attached.");
            Assert(chain?.SegmentCount == 8, "The scorpion IK segment count was not loaded.");
            scorpion.Free();
        }

        EnemyController? wolf = factory.Create("wolf");
        Assert(wolf is not null, "The wolf could not be created.");
        if (wolf is not null)
        {
            PredatorBehaviorController? behavior =
                wolf.GetNodeOrNull<PredatorBehaviorController>("PredatorBehaviorController");
            Assert(behavior is not null, "The wolf predator behavior was not attached.");
            Assert(behavior?.BehaviorTier == nameof(PredatorTier.Wolf),
                "The wolf behavior tier was not configured.");
            wolf.Free();
        }

        Assert(factory.Create("id_inexistente") is null,
            "An unknown enemy ID did not fail through the documented null result.");

        GD.Print(
            $"Enemy factory tests: {(_failures == 0 ? "PASS" : "FAIL")}; profiles={createdCount}; cases=18.");
        factory.Dispose();
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Assert(bool condition, string message)
    {
        if (!condition)
        {
            _failures++;
            GD.PushError(message);
        }
    }

    private void AssertProceduralVisual(
        EnemyData? data,
        ShaderMaterial material,
        string expectedArchetype,
        int expectedPartCount)
    {
        if (data is null)
        {
            Assert(false, $"Procedural visual profile '{expectedArchetype}' is missing.");
            return;
        }

        var visual = new ProceduralEnemyVisualBinder { ToonMaterial = material };
        visual.Configure(data);
        GetTree().Root.AddChild(visual);
        Assert(visual.Archetype == expectedArchetype,
            $"Enemy visual archetype for '{data.Id}' was not '{expectedArchetype}'.");
        Assert(visual.GetChildCount() == expectedPartCount,
            $"Enemy visual '{data.Id}' did not generate {expectedPartCount} primitive parts.");
        visual.Free();
    }
}
