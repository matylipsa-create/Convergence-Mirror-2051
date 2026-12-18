using System;
using Godot;
using ConquerOfDarkness;
using Sinerys.Vision.Combat;
using Sinerys.Vision.Progression;
using Sinerys.Vision.Progression.Effects;

namespace ConquerOfDarkness;

public partial class MutagenSystemTestRunner : Node
{
    private int _failures;
    private int _passed;

    public override async void _Ready()
    {
        try
        {
            MutagenSystem system = GetNode<MutagenSystem>("/root/MutagenSystem");
            RunTest("Activating a mutagen spends EVE and a syringe restores it", () =>
            {
                system.SetActiveMutagen("mutagen_regeneration");
                float before = system.CurrentEve;
                Assert(system.TryActivate("mutagen_regeneration"), "Regeneration failed to activate.");
                AssertEqual(before - 25.0f, system.CurrentEve, "EVE after activation");
                Assert(system.TryRestoreEve(10.0f), "An EVE syringe failed to restore energy.");
                AssertEqual(before - 15.0f, system.CurrentEve, "EVE after syringe pickup");
            });

            float eveBeforeRegeneration = system.CurrentEve;
            await ToSignal(GetTree().CreateTimer(1.1), SceneTreeTimer.SignalName.Timeout);
            RunTest("EVE regenerates over time", () =>
            {
                Assert(system.CurrentEve > eveBeforeRegeneration, "EVE did not regenerate.");
                Assert(system.CurrentEve <= system.MaxEve, "EVE exceeded its maximum.");
            });

            RunTest("Each successful use awards mutagen XP", () =>
            {
                AssertEqual(1, system.GetExperience("mutagen_regeneration"), "Regeneration XP after first cast");
            });

            RunTest("One hundred uses advance mutagen mastery", () =>
            {
                for (int use = 1; use < 100; use++)
                    system.RegisterUse("mutagen_regeneration");

                AssertEqual(100, system.GetExperience("mutagen_regeneration"), "Regeneration XP at 100 uses");
                AssertEqual(2, system.GetLevel("mutagen_regeneration"), "Regeneration mastery level");
            });

            RunTest("Weapon fire and mutagen cast work in the same frame", TestDualWield);
            RunTest("Player has a procedural EVE mutation visual", TestMutationVisual);
            RunTest("Amplifier stone advances the target mutagen only", TestAmplifierStone);
            RunTest("Cycle action changes the selected mutagen", TestMutagenCycle);
            RunTest("All five mutagens and their gameplay effects work", TestAllBaseMutagens);

            GD.Print($"Mutagen system tests: {(_failures == 0 ? "PASS" : "FAIL")}; passed={_passed}/9.");
            double headlessFps = Performance.GetMonitor(Performance.Monitor.TimeFps);
            double renderBufferBytes = Performance.GetMonitor(Performance.Monitor.RenderBufferMemUsed);
            GD.Print(
                $"MUTAGEN_BENCHMARK fps={headlessFps:F1}; renderBufferBytes={renderBufferBytes:F0}; " +
                $"fps120TargetMet={headlessFps >= 120.0}; " +
                "note=headless renderer metrics are not Intel HD hardware measurements.");
            GetTree().Quit(_failures == 0 ? 0 : 1);
        }
        catch (Exception exception)
        {
            GD.PushError($"Mutagen system test runner failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private void TestDualWield()
    {
        MutagenSystem system = GetNode<MutagenSystem>("/root/MutagenSystem");
        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn")
            ?? throw new InvalidOperationException("Player scene could not be loaded.");
        Node3D player = playerScene.Instantiate<Node3D>();
        AddChild(player);

        DualWieldController dualWield = player.GetNode<DualWieldController>("DualWieldController");
        WeaponController weapon = player.GetNode<WeaponController>(
            "CameraPivot/Camera3D/WeaponController");
        float baseWeaponDamage = weapon.Damage;
        system.TryRestoreEve(system.MaxEve);
        Assert(system.SetActiveMutagen("mutagen_strength"), "Strength could not be selected.");
        int firedSignals = 0;
        int castSignals = 0;
        int heartbeatSignals = 0;
        dualWield.WeaponFired += OnWeaponFired;
        dualWield.MutagenCast += OnMutagenCast;
        FourthWallSystem fourthWall = GetNode<FourthWallSystem>("/root/FourthWall");
        fourthWall.Heartbeat += OnHeartbeat;
        try
        {
            Assert(dualWield.FireWeapon(Vector3.Forward), "Weapon firing failed.");
            Assert(dualWield.TryCastActiveMutagen(), "Mutagen cast failed alongside weapon fire.");
            AssertEqual(1, firedSignals, "Dual-wield weapon signal count");
            AssertEqual(1, castSignals, "Dual-wield mutagen signal count");
            AssertEqual(1, heartbeatSignals, "Fourth-wall heartbeat on cast");
            Assert(GetNode<MusicDirector>(
                "/root/Orchestrator/MusicManager/MusicDirector").CurrentMood == MusicMood.Combat,
                "Strength cast did not select the Combat music mood.");
            // BiologicalPilotMirror applies 0.95 first: 24 base damage becomes 22.8, then Strength yields 34.2.
            AssertEqual(baseWeaponDamage * 1.5f, weapon.Damage, "Strength mutagen weapon damage");
            system.Deactivate("mutagen_strength");
            AssertEqual(baseWeaponDamage, weapon.Damage, "Weapon damage after strength effect removal");
        }
        finally
        {
            dualWield.WeaponFired -= OnWeaponFired;
            dualWield.MutagenCast -= OnMutagenCast;
            fourthWall.Heartbeat -= OnHeartbeat;
            player.Free();
        }

        void OnWeaponFired() => firedSignals++;
        void OnMutagenCast(string _) => castSignals++;
        void OnHeartbeat(float _) => heartbeatSignals++;
    }

    private void TestAmplifierStone()
    {
        MutagenSystem system = GetNode<MutagenSystem>("/root/MutagenSystem");
        int mutagenLevelBefore = system.GetLevel("mutagen_anomaly");
        int unrelatedMutagenLevel = system.GetLevel("mutagen_speed");
        Assert(system.ApplyAmplifierStone("mutagen_anomaly", 1), "Amplifier stone did not apply.");
        AssertEqual(mutagenLevelBefore + 1, system.GetLevel("mutagen_anomaly"), "Anomaly mastery after stone");
        AssertEqual(unrelatedMutagenLevel, system.GetLevel("mutagen_speed"),
            "Stone changed a mutagen other than its target.");
        AssertEqual(100, system.GetExperience("mutagen_anomaly"), "Stone mastery XP threshold");
    }

    private void TestMutationVisual()
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn")
            ?? throw new InvalidOperationException("Player scene could not be loaded.");
        Node3D player = playerScene.Instantiate<Node3D>();
        try
        {
            MeshInstance3D visual = player.GetNode<MeshInstance3D>("MutationVisual");
            Assert(visual.Mesh is CapsuleMesh, "Mutation visual must use the lightweight capsule mesh.");
            Assert(visual.MaterialOverride is ShaderMaterial,
                "Mutation visual must use its procedural shader material.");
            Assert(visual.IsInGroup("MutagenVisual"),
                "Mutation visual must be preserved by the global style manager.");
            Assert(player.GetNodeOrNull<MutagenMutationVisual>("MutagenMutationVisual") is not null,
                "Player mutation visual controller is missing.");
        }
        finally
        {
            player.Free();
        }
    }

    private void TestMutagenCycle()
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn")
            ?? throw new InvalidOperationException("Player scene could not be loaded.");
        Node3D player = playerScene.Instantiate<Node3D>();
        AddChild(player);

        DualWieldController dualWield = player.GetNode<DualWieldController>("DualWieldController");
        try
        {
            MutagenSystem system = GetNode<MutagenSystem>("/root/MutagenSystem");
            system.SetActiveMutagen("mutagen_regeneration");
            Assert(InputMap.HasAction("cycle_mutagen"), "Cycle action is missing from Input Map.");
            Assert(dualWield.CycleMutagen(), "Mutagen cycle action failed.");
            Assert(system.ActiveMutagenId == "mutagen_strength", "Cycle did not select the next mutagen.");
        }
        finally
        {
            player.Free();
        }
    }

    private void TestAllBaseMutagens()
    {
        var isolatedSystem = new MutagenSystem
        {
            MaxEve = 500.0f,
            EveRegenPerSecond = 0.0f
        };
        AddChild(isolatedSystem);
        try
        {
            AssertEqual(5, isolatedSystem.GetCatalog().Mutagens.Count, "Base mutagen count");
            AssertEqual(20, isolatedSystem.GetCatalog().SubMutagens.Count, "Sub-mutagen count");
            AssertEqual(5, isolatedSystem.GetCatalog().Stones.Count, "Amplifier stone count");
            foreach (MutagenDefinition definition in isolatedSystem.GetCatalog().Mutagens)
                Assert(isolatedSystem.TryActivate(definition.Id), $"{definition.Id} failed to activate.");

            PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn")
                ?? throw new InvalidOperationException("Player scene could not be loaded.");
            PackedScene hudScene = GD.Load<PackedScene>("res://Scenes/UI/HUDLayer.tscn")
                ?? throw new InvalidOperationException("HUD scene could not be loaded.");
            Node3D player = playerScene.Instantiate<Node3D>();
            HUDLayer hud = hudScene.Instantiate<HUDLayer>();
            AddChild(player);
            AddChild(hud);
            try
            {
                VerifyRegenerationEffect(isolatedSystem, player);
                VerifyStrengthEffect(isolatedSystem, player);
                VerifySpeedEffect(isolatedSystem, player);
                VerifyPerceptionEffect(isolatedSystem, player, hud);
                VerifyAnomalyEffect(isolatedSystem, player);
            }
            finally
            {
                player.Free();
                hud.Free();
            }
        }
        finally
        {
            isolatedSystem.Free();
        }
    }

    private static void VerifyRegenerationEffect(MutagenSystem system, Node3D playerNode)
    {
        PlayerController player = (PlayerController)playerNode;
        player.ApplyDamage(20.0f);
        var effect = new RegenerationEffect();
        effect.Apply(player, system, system.GetDefinition("mutagen_regeneration").Levels[0]);
        effect._Process(1.0);
        // npc_opt_rattrap starts below 0.40 stability (38.5%), so 20 damage scales to 25; healing restores 5.
        AssertEqual(80.0f, player.Health, "Regeneration healing per second");
        effect.Remove();
        effect.Free();
    }

    private static void VerifyStrengthEffect(MutagenSystem system, Node3D playerNode)
    {
        PlayerController player = (PlayerController)playerNode;
        WeaponController weapon = player.GetNode<WeaponController>(
            "CameraPivot/Camera3D/WeaponController");
        float baseWeaponDamage = weapon.Damage;
        var effect = new StrengthEffect();
        effect.Apply(player, system, system.GetDefinition("mutagen_strength").Levels[0]);
        AssertEqual(baseWeaponDamage * 1.5f, weapon.Damage, "Strength effect damage boost");
        effect.Remove();
        AssertEqual(baseWeaponDamage, weapon.Damage, "Strength effect restoration");
        effect.Free();
    }

    private static void VerifySpeedEffect(MutagenSystem system, Node3D playerNode)
    {
        PlayerController player = (PlayerController)playerNode;
        float originalSpeed = player.CurrentMovementSpeed;
        var effect = new SpeedEffect();
        effect.Apply(player, system, system.GetDefinition("mutagen_speed").Levels[0]);
        AssertEqual(originalSpeed * 1.8f, player.CurrentMovementSpeed, "Speed effect movement boost");
        effect.Remove();
        AssertEqual(originalSpeed, player.CurrentMovementSpeed, "Speed effect restoration");
        effect.Free();
    }

    private void VerifyPerceptionEffect(MutagenSystem system, Node3D playerNode, HUDLayer hud)
    {
        var invisibleEnemy = new Node3D { Name = "InvisibleMutagenTestEnemy", Visible = false };
        invisibleEnemy.AddToGroup("Enemies");
        invisibleEnemy.AddToGroup("Invisible");
        AddChild(invisibleEnemy);

        var effect = new PerceptionEffect();
        effect.Apply(
            (PlayerController)playerNode,
            system,
            system.GetDefinition("mutagen_perception").Levels[0]);
        Assert(invisibleEnemy.Visible, "Perception did not reveal an invisible enemy.");
        Assert(invisibleEnemy.IsInGroup("MutagenMarked"), "Perception did not mark an enemy.");
        Assert(hud.GetNode<ColorRect>("Overlay/MantisVisionOverlay").Visible,
            "Perception did not enable the Mantis HUD overlay.");
        Assert(playerNode.GetNode<MeshInstance3D>(
                "CameraPivot/Camera3D/MantisVisionPostProcess").Visible,
            "Perception did not enable the active camera's Mantis post-process slot.");
        effect.Remove();
        Assert(!invisibleEnemy.Visible, "Perception did not restore enemy visibility.");
        Assert(!invisibleEnemy.IsInGroup("MutagenMarked"), "Perception did not remove its marker.");
        Assert(!hud.GetNode<ColorRect>("Overlay/MantisVisionOverlay").Visible,
            "Perception did not disable the Mantis HUD overlay on removal.");
        Assert(!playerNode.GetNode<MeshInstance3D>(
                "CameraPivot/Camera3D/MantisVisionPostProcess").Visible,
            "Perception did not disable the active camera's Mantis post-process slot.");
        invisibleEnemy.Free();
        effect.Free();
    }

    private void VerifyAnomalyEffect(MutagenSystem system, Node3D playerNode)
    {
        EnemyController enemy = new() { MaxHealth = 100.0f };
        enemy.AddToGroup("Enemies");
        AddChild(enemy);
        int breachSignals = 0;
        system.AnomalyBreachRequested += OnBreachRequested;
        var effect = new AnomalyEffect();
        try
        {
            effect.Apply(
                (PlayerController)playerNode,
                system,
                system.GetDefinition("mutagen_anomaly").Levels[0]);
            AssertEqual(1, breachSignals, "Anomaly breach request signal");
        }
        finally
        {
            system.AnomalyBreachRequested -= OnBreachRequested;
            effect.Remove();
            effect.Free();
            enemy.Free();
        }

        void OnBreachRequested(Vector3 origin, float radius, float damage, float duration)
        {
            _ = origin;
            _ = radius;
            _ = damage;
            _ = duration;
            breachSignals++;
        }
    }

    private void RunTest(string name, Action test)
    {
        try
        {
            test();
            _passed++;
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
            throw new InvalidOperationException(message);
    }

    private static void AssertEqual(float expected, float actual, string message)
    {
        if (!Mathf.IsEqualApprox(expected, actual))
            throw new InvalidOperationException($"{message}: expected {expected}, got {actual}.");
    }

    private static void AssertEqual(int expected, int actual, string message)
    {
        if (actual != expected)
            throw new InvalidOperationException($"{message}: expected {expected}, got {actual}.");
    }
}
