using System;
using Godot;
using ConquerOfDarkness.AI.Executors;

namespace ConquerOfDarkness;

public partial class GambitExecutorTestRunner : Node
{
    private int _failures;
    private int _cases;

    public override void _Ready()
    {
        TestCoverSystem();
        TestHealSystem();
        TestGrenadeSystem();
        TestAgroSystem();
        TestDefendSystem();
        TestMovementProfile();
        TestMemoryComponent();
        TestSquadController();

        GD.Print($"Gambit executor tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases={_cases}.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestCoverSystem()
    {
        var npc = new Node3D { Name = "cover_npc" };
        var cover = new Node3D { Name = "cover_point" };
        AddChild(npc);
        AddChild(cover);
        cover.AddToGroup("Cover");
        var executor = AddExecutor(new CoverSystem { CooldownSeconds = 5.0f });
        int successes = 0;
        int failures = 0;
        executor.ExecutionSucceeded += (_, _) => successes++;
        executor.ExecutionFailed += (_, _) => failures++;
        bool success = executor.TryExecute(new GambitExecutorContext(npc));
        bool cooldownBlocked = !executor.TryExecute(new GambitExecutorContext(npc));
        Assert(success && cooldownBlocked && successes == 1 && failures == 1 &&
            npc.HasMeta("GambitCoverTarget"),
            "CoverSystem did not find cover or enforce per-NPC cooldown signals.");
        executor.QueueFree();
        npc.QueueFree();
        cover.QueueFree();
    }

    private void TestHealSystem()
    {
        var npc = new Node3D { Name = "medic" };
        var ally = new Node3D { Name = "injured_ally" };
        AddChild(npc);
        AddChild(ally);
        bool consumed = false;
        float healed = 0.0f;
        var executor = AddExecutor(new HealSystem { CooldownSeconds = 0.0f });
        var context = new GambitExecutorContext(npc)
        {
            InjuredAlly = ally,
            MedkitAvailable = true,
            ConsumeMedkit = () => { consumed = true; return true; },
            HealTarget = (_, amount) => { healed = amount; return true; }
        };
        Assert(executor.TryExecute(context) && consumed && healed > 0.0f,
            "HealSystem did not consume a medkit and heal its ally.");
        executor.QueueFree();
        npc.QueueFree();
        ally.QueueFree();
    }

    private void TestGrenadeSystem()
    {
        var npc = new Node3D { Name = "grenadier" };
        var targetA = GD.Load<PackedScene>("res://Scenes/Combat/Destructible.tscn").Instantiate<Destructible>();
        var targetB = GD.Load<PackedScene>("res://Scenes/Combat/Destructible.tscn").Instantiate<Destructible>();
        AddChild(npc);
        AddChild(targetA);
        AddChild(targetB);
        targetA.AddToGroup("Enemies");
        targetB.AddToGroup("Enemies");
        targetA.GlobalPosition = new Vector3(1.0f, 0.0f, 0.0f);
        targetB.GlobalPosition = new Vector3(2.0f, 0.0f, 0.0f);
        var executor = AddExecutor(new GrenadeSystem
        {
            CooldownSeconds = 0.0f,
            MinimumTargets = 2
        });
        var context = new GambitExecutorContext(npc)
        {
            GrenadeAvailable = true,
            ConsumeGrenade = () => true,
            GrenadeDamage = 10.0f,
            GrenadeRadius = 5.0f
        };
        Assert(executor.TryExecute(context) &&
            Mathf.IsEqualApprox(targetA.CurrentHealth, 92.0f) &&
            Mathf.IsEqualApprox(targetB.CurrentHealth, 94.0f),
            "GrenadeSystem did not damage the nearby enemy group.");
        executor.QueueFree();
        npc.QueueFree();
        targetA.QueueFree();
        targetB.QueueFree();
    }

    private void TestAgroSystem()
    {
        var npc = new Node3D { Name = "agro_npc" };
        var lowThreat = new Node3D { Name = "low_threat" };
        var highThreat = new Node3D { Name = "high_threat" };
        AddChild(npc);
        AddChild(lowThreat);
        AddChild(highThreat);
        highThreat.SetMeta("ThreatScore", 10.0f);
        lowThreat.SetMeta("ThreatScore", 1.0f);
        Node3D? selected = null;
        var executor = AddExecutor(new AgroSystem { CooldownSeconds = 0.0f });
        var context = new GambitExecutorContext(npc)
        {
            NearbyEnemies = new[] { lowThreat, highThreat },
            SetTarget = target => selected = target
        };
        Assert(executor.TryExecute(context) && selected == highThreat,
            "AgroSystem did not select the highest-threat enemy.");
        executor.QueueFree();
        npc.QueueFree();
        lowThreat.QueueFree();
        highThreat.QueueFree();
    }

    private void TestDefendSystem()
    {
        var npc = new Node3D { Name = "defender" };
        var ally = new Node3D { Name = "attacked_ally" };
        AddChild(npc);
        AddChild(ally);
        Node3D? protectedAlly = null;
        var executor = AddExecutor(new DefendSystem { CooldownSeconds = 0.0f });
        var context = new GambitExecutorContext(npc)
        {
            AttackedAlly = ally,
            ProtectAlly = target => protectedAlly = target
        };
        Assert(executor.TryExecute(context) && protectedAlly == ally,
            "DefendSystem did not respond to an attacked ally.");
        executor.QueueFree();
        npc.QueueFree();
        ally.QueueFree();
    }

    private void TestMovementProfile()
    {
        MovementProfile profile = MovementProfileCatalog.Get("STALKER");
        MovementProfile brute = MovementProfileCatalog.Get("BRUTE");
        MovementProfile swarm = MovementProfileCatalog.Get("SWARM");
        MovementProfile aberrant = MovementProfileCatalog.Get("ABERRANT");
        MovementProfile colossal = MovementProfileCatalog.Get("COLOSSAL");
        var enemy = new EnemyController();
        var movement = new MovementComponent();
        enemy.AddChild(movement);
        movement.SetProfile(profile);
        Assert(Mathf.IsEqualApprox(enemy.MoveSpeed, 6.0f) &&
            Mathf.IsEqualApprox(enemy.RotationSpeed, 8.0f) &&
            enemy.MovementCircle && enemy.Stability == 7,
            "STALKER movement profile was not applied to its enemy.");
        Assert(brute.Speed == 350.0f && brute.TurnRate == 3.0f &&
            brute.Aggression == 8 && brute.Stability == 9 &&
            brute.Pause == MovementPause.Medium,
            "BRUTE movement profile does not match its authored values.");
        Assert(swarm.Speed == 500.0f && swarm.TurnRate == 10.0f &&
            swarm.GroupBias == "HIGH" && swarm.Stability == 2,
            "SWARM movement profile does not match its authored values.");
        Assert(aberrant.SpeedRange is { Length: 2 } &&
            aberrant.SpeedRange[0] == 200.0f && aberrant.SpeedRange[1] == 550.0f &&
            aberrant.TurnRateRange is { Length: 2 } &&
            aberrant.TurnRateRange[0] == 2.0f && aberrant.TurnRateRange[1] == 9.0f &&
            aberrant.MovementGlitch,
            "ABERRANT movement randomization does not match its authored ranges.");
        Assert(colossal.Speed == 200.0f && colossal.TurnRate == 2.0f &&
            colossal.Aggression == 9 && colossal.Stability == 10 &&
            colossal.ShockwaveStep && colossal.Pause == MovementPause.Long,
            "COLOSSAL movement profile does not match its authored values.");
        enemy.Free();
    }

    private void TestMemoryComponent()
    {
        var memory = new MemoryComponent();
        for (int index = 1; index <= MemoryComponent.Capacity + 2; index++)
            memory.RecordDamage(index);

        MemoryEvent newest = memory.GetRecentEvent(0);
        MemoryEvent oldest = memory.GetRecentEvent(MemoryComponent.Capacity - 1);
        Assert(memory.Count == MemoryComponent.Capacity &&
            Mathf.IsEqualApprox(newest.Value, MemoryComponent.Capacity + 2) &&
            Mathf.IsEqualApprox(oldest.Value, 3.0f),
            "MemoryComponent did not preserve the newest 20 ring-buffer events.");
        Assert(memory.GetPriorityModifier(GambitAction.TakeCover) > 0.0f,
            "Recent damage did not raise the cover utility weight.");
        memory.Free();
    }

    private void TestSquadController()
    {
        var squad = new SquadController { Name = "squad" };
        var member = new Node3D { Name = "squad_member" };
        var enemy = new Node3D { Name = "squad_enemy" };
        var cover = new Node3D { Name = "squad_cover" };
        AddChild(squad);
        AddChild(member);
        AddChild(enemy);
        AddChild(cover);
        cover.AddToGroup("Cover");
        enemy.AddToGroup("Enemies");
        squad.AddMember(member, SquadRole.Cover);
        squad.SetFocusTarget(enemy);
        squad.UpdateSquadNow();
        Assert(member.HasMeta("SquadMoveTarget") &&
            member.GetMeta("SquadState").AsString() == "cover",
            "SquadController did not assign cover-based movement.");
        squad.SetRetreating(true);
        squad.UpdateSquadNow();
        Assert(member.GetMeta("SquadState").AsString() == "retreat",
            "SquadController did not switch its member to retreat.");
        squad.QueueFree();
        member.QueueFree();
        enemy.QueueFree();
        cover.QueueFree();
    }

    private T AddExecutor<T>(T executor) where T : GambitExecutor
    {
        AddChild(executor);
        return executor;
    }

    private void Assert(bool condition, string message)
    {
        _cases++;
        if (condition)
            return;

        _failures++;
        GD.PushError(message);
    }
}
