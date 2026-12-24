using System;
using System.Collections.Generic;
using ConquerOfDarkness.Systems;
using Godot;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace ConquerOfDarkness;

public partial class CombatDamageTestRunner : Node
{
    private int _failures;
    private int _testsRun;

    public override void _Ready()
    {
        RunTest("Mobile attack deals exact damage at 2 units", TestMobileAttackInRange);
        RunTest("Enemy attack deals no damage at 10 units", TestEnemyAttackOutOfRange);
        RunTest("Enemy damage rejects non-finite values", TestEnemyDamageRejectsNonFiniteValues);
        RunTest("Colossal sphere damages all three players in range", TestColossalAreaAttack);
        RunTest("Weak-point damage uses the highest multiplier", TestWeakPointMultipliers);
        RunTest("Player death signal is emitted only once", TestPlayerDiesOnce);
        RunTest("Mitigation item catalog loads all equipment and consumables", TestMitigationCatalog);
        RunTest("ARS armor mitigates physical damage and activates STF at low health", TestArmorMitigationAndStf);
        RunTest("RMM Juggernaut protects impact and resists horde knockback", TestRmmJuggernaut);
        RunTest("Blackout helmet prevents sonic sanity drain", TestSonicImmunity);
        RunTest("Food buffs expire and affect player stats", TestFoodBuffDuration);
        RunTest("Paranoia gambit raises critical chance while fractured", TestParanoiaCriticalChance);
        RunTest("Imaginary stability increases incoming damage by 25 percent", TestImaginaryDamagePenalty);
        RunTest("Unchanged stability does not emit duplicate change signals", TestStabilityChangeNotifications);
        RunTest("Moral veto blocks friendly fire and consumes granted adrenaline", TestMoralVeto);
        RunTest("Arsenal catalogs classify source items and build a four-operator loadout", TestArsenalCatalog);
        RunTest("Specialized catalogs validate and link all four data sources", TestSpecializedCatalogs);
        RunTest("Swarm manager enforces boss, elite, and nearby horde limits", TestSwarmDensityLimits);
        RunTest("Breach director adapts pressure and distortion to stability", TestBreachDirector);
        RunTest("Gravitational lens activates and curves projectiles around a mythic boss", TestGravitationalLens);
        RunTest("Spectrum visor reveals aberrations and drains mental stability", TestSpectrumVisor);
        RunTest("Unified point-line shader loads with parametric vector-field support", TestPointLineShader);
        RunTest("Internal offline workflow applies chained trigger filters and actions", TestInternalWorkflow);
        RunTest("Player tactical LIDAR toggles its cyan point-cloud scanner", TestTacticalLidar);

        CleanupCreatedNodes();
        GD.Print($"Combat damage tests: {_testsRun - _failures}/{_testsRun} passed.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void CleanupCreatedNodes()
    {
        for (int index = GetChildCount() - 1; index >= 0; index--)
        {
            FreeNodeRecursive(GetChild(index));
        }
    }

    private static void FreeNodeRecursive(Node node)
    {
        for (int index = node.GetChildCount() - 1; index >= 0; index--)
        {
            FreeNodeRecursive(node.GetChild(index));
        }
        node.Free();
    }

    private void TestMobileAttackInRange()
    {
        MobileEntityController attacker = new();
        PlayerController player = CreatePlayer(new Vector3(0.0f, 0.0f, 2.0f));
        AddChild(attacker);
        attacker.EmitSignal(MobileEntityController.SignalName.AttackRequested, player);
        AssertEqual(player.MaxHealth - 10.0f, player.Health, "Player health after a 10-damage attack");
    }

    private void TestEnemyAttackOutOfRange()
    {
        EnemyController attacker = new();
        PlayerController player = CreatePlayer(new Vector3(0.0f, 0.0f, 10.0f));
        AddChild(attacker);
        attacker.EmitSignal(EnemyController.SignalName.AttackRequested, player);
        AssertEqual(player.MaxHealth, player.Health, "Player health outside the attack range");
    }

    private static void TestEnemyDamageRejectsNonFiniteValues()
    {
        EnemyController enemy = new();
        MobileEntityController mobileEnemy = new();
        ColossalWeakPoint weakPoint = new();
        AssertThrows<ArgumentOutOfRangeException>(() => enemy.ApplyDamage(float.NaN));
        AssertThrows<ArgumentOutOfRangeException>(
            () => mobileEnemy.ApplyDamage(float.PositiveInfinity));
        AssertThrows<ArgumentOutOfRangeException>(
            () => weakPoint.ApplyDamage(float.NegativeInfinity));
        enemy.Free();
        mobileEnemy.Free();
        weakPoint.Free();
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
            AssertEqual(player.MaxHealth - 20.0f, player.Health, "Player health after the colossal area attack");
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

    private static void TestMitigationCatalog()
    {
        MitigationItemCatalog catalog = MitigationItemCatalog.Load();
        AssertEqual(10, catalog.ConsumableCount, "Consumable item count");
        AssertEqual(8, catalog.EquipmentCount, "Equipment item count");
    }

    private static void TestArmorMitigationAndStf()
    {
        MitigationItemCatalog catalog = MitigationItemCatalog.Load();
        if (!catalog.TryGetEquipment("armor_ars_tactical_suit", out EquipmentItem? armor) ||
            armor is null)
        {
            throw new InvalidOperationException("ARS armor is missing from the mitigation catalog.");
        }

        var stats = new OperatorStats { MaxHealth = 100.0f, CurrentHealth = 100.0f };
        float normalHit = CombatMitigationEngine.CalculateFinalDamage(
            10.0f, CombatDamageTypes.Physical, stats, armor, new ConsumableBuffs(), 1.0f);
        AssertEqual(6.0f, normalHit, "Physical damage after ballistic protection");

        stats.CurrentHealth = 100.0f;
        float stfHit = CombatMitigationEngine.CalculateFinalDamage(
            120.0f, CombatDamageTypes.Physical, stats, armor, new ConsumableBuffs(), 1.0f);
        AssertEqual(36.0f, stfHit, "Physical damage after ballistic and STF mitigation");
        if (!armor.IsStfSolidified)
            throw new InvalidOperationException("STF did not activate when health crossed its threshold.");
        armor.AdvanceTime(3.1f);
        if (armor.IsStfSolidified)
            throw new InvalidOperationException("STF did not expire after its configured duration.");
    }

    private void TestRmmJuggernaut()
    {
        PlayerController player = CreatePlayer(Vector3.Zero);
        float originalSpeed = player.CurrentMovementSpeed;
        player.EquipEquipment("armor_rmm_juggernaut");
        AssertEqual(originalSpeed * 0.8f, player.CurrentMovementSpeed, "Juggernaut equipped movement speed");
        player.ApplyHordeKnockback(Vector3.One);
        AssertEqual(0.0f, player.Velocity.Length(), "Juggernaut horde knockback immunity");

        MitigationItemCatalog catalog = MitigationItemCatalog.Load();
        EquipmentItem juggernaut = catalog.CreateEquipmentRuntimeInstance("armor_rmm_juggernaut");
        var stats = new OperatorStats { MaxHealth = 100.0f, CurrentHealth = 100.0f };
        float impactDamage = CombatMitigationEngine.CalculateFinalDamage(
            100.0f,
            CombatDamageTypes.Physical,
            stats,
            juggernaut,
            new ConsumableBuffs(),
            1.0f);
        AssertEqual(20.0f, impactDamage, "Juggernaut impact damage after 80% absorption");
        AssertEqual(0.8f, juggernaut.MovementSpeedMultiplier, "Juggernaut movement multiplier");
        if (!juggernaut.HordeKnockbackImmunity)
            throw new InvalidOperationException("Juggernaut does not provide horde knockback immunity.");
    }

    private static void TestSonicImmunity()
    {
        MitigationItemCatalog catalog = MitigationItemCatalog.Load();
        if (!catalog.TryGetEquipment("helmet_blackout_sensory", out EquipmentItem? helmet) ||
            helmet is null)
        {
            throw new InvalidOperationException("Blackout helmet is missing from the mitigation catalog.");
        }

        var stats = new OperatorStats
        {
            MaxHealth = 100.0f,
            CurrentHealth = 100.0f,
            MentalTraumaResistance = 0.0f
        };
        float damage = CombatMitigationEngine.CalculateFinalDamage(
            100.0f,
            CombatDamageTypes.SonicSanityDrain,
            stats,
            null,
            helmet,
            new ConsumableBuffs(),
            1.0f);
        AssertEqual(0.0f, damage, "Sonic sanity damage with Blackout helmet");
    }

    private static void TestFoodBuffDuration()
    {
        MitigationItemCatalog catalog = MitigationItemCatalog.Load();
        if (!catalog.TryGetConsumable("food_tortas_fritas", out ConsumableItem? food) ||
            food is null)
        {
            throw new InvalidOperationException("Tortas fritas are missing from the mitigation catalog.");
        }

        var buffs = new ConsumableBuffs();
        if (!buffs.Apply(food))
            throw new InvalidOperationException("Food buff was not applied.");
        AssertEqual(0.25f, buffs.MaxHpBuffPercentage, "Food maximum-health buff");
        buffs.AdvanceTime(1800.0f);
        AssertEqual(0.0f, buffs.MaxHpBuffPercentage, "Food maximum-health buff after expiry");
    }

    private static void TestParanoiaCriticalChance()
    {
        var stats = new OperatorStats
        {
            IsFractured = true,
            CriticalChanceWhenFractured = 0.25f
        };
        float criticalChance = CombatMitigationEngine.CalculateParanoiaCriticalChance(
            0.10f, stats, 0.38f, paranoiaGambitActive: true);
        AssertEqual(0.60f, criticalChance, "Critical chance with fractured gambit");
    }

    private static void TestImaginaryDamagePenalty()
    {
        var stats = new OperatorStats { MaxHealth = 200.0f, CurrentHealth = 200.0f };
        float damage = CombatMitigationEngine.CalculateFinalDamage(
            100.0f,
            CombatDamageTypes.Physical,
            stats,
            null,
            new ConsumableBuffs(),
            0.39f);
        AssertEqual(125.0f, damage, "Incoming damage below the imaginary threshold");
    }

    private void TestStabilityChangeNotifications()
    {
        PlayerController player = CreatePlayer(Vector3.Zero);
        int changes = 0;
        player.MentalStabilityChanged += _ => changes++;

        player.SetMentalStability(player.MentalStability);
        AssertEqual(0, changes, "Stability signal count after an unchanged value");

        player.SetMentalStability(0.75f);
        player.SetMentalStability(0.75f);
        AssertEqual(1, changes, "Stability signal count after one actual change");
    }

    private void TestMoralVeto()
    {
        PlayerController attacker = CreatePlayer(Vector3.Zero);
        PlayerController target = CreatePlayer(Vector3.Right);
        attacker.SetMentalStability(0.0f);
        target.ApplyDamageFrom(10.0f, attacker);
        AssertEqual(target.MaxHealth, target.Health, "Friendly-fire damage while human veto is active");

        attacker.GrantConsumable("item_dea_adrenaline");
        if (attacker.AvailableAdrenalineDoses != 0)
            throw new InvalidOperationException("Human veto did not consume the granted emergency dose.");

        attacker.SetMentalStability(1.0f);
        target.ApplyDamageFrom(10.0f, attacker);
        AssertEqual(target.MaxHealth - 10.0f, target.Health, "Friendly-fire damage after the veto is lifted");
    }

    private void TestArsenalCatalog()
    {
        ArsenalCatalog catalog = ArsenalCatalog.Load();
        AssertEqual(12, catalog.WeaponCount, "Weapon count from source catalog");
        AssertEqual(10, catalog.GadgetCount, "Deployable gadget count");
        AssertEqual(10, catalog.ConsumableCount, "Consumable count from mitigation catalog");
        AssertEqual(8, catalog.ArsArmorCount, "ARS equipment count");
        AssertEqual(40, catalog.Count, "Complete arsenal item count");
        if (!catalog.IsComplete || catalog.MissingItemCount != 0)
            throw new InvalidOperationException("The arsenal does not meet all 40 configured item targets.");

        string[] operators = { "eco1-1", "eco1-2", "eco1-3", "eco1-4" };
        var assignments = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["eco1-1"] = new[] { "sidearm_9mm", "gadget_emp_turret", "item_dea_adrenaline", "armor_ars_tactical_suit" },
            ["eco1-2"] = new[] { "service_rifle" },
            ["eco1-3"] = new[] { "pump_shotgun" },
            ["eco1-4"] = new[] { "precision_rifle" }
        };
        IReadOnlyList<OperatorArsenalLoadout> loadout =
            catalog.BuildEcoOneLoadout(operators, assignments);
        AssertEqual(4, loadout.Count, "Eco 1 loadout operator count");
        AssertEqual("gadget_emp_turret", loadout[0].Gadgets[0], "Assigned gadget id");

        string[] newGadgets =
        {
            "gadget_distortion_beacon",
            "gadget_spectral_telemetry_module",
            "gadget_directional_field_emitter",
            "gadget_scout_sensor_drone",
            "gadget_stf_resupply_cache"
        };
        foreach (string gadgetId in newGadgets)
        {
            if (!catalog.TryGet(gadgetId, out ArsenalItem? item) ||
                item is not { Category: ArsenalCategory.Gadget })
                throw new InvalidOperationException($"Gadget '{gadgetId}' did not resolve as a deployable arsenal entry.");
        }
    }

    private static void TestSwarmDensityLimits()
    {
        var manager = new SwarmDensityManager();
        try
        {
            manager.RegisterSpawn(EnemyCategory.Boss);
            if (manager.CanSpawnEnemy(EnemyCategory.Boss))
                throw new InvalidOperationException("Swarm manager allowed a second boss.");

            for (int index = 0; index < 3; index++)
                manager.RegisterSpawn(EnemyCategory.Elite);
            if (manager.CanSpawnEnemy(EnemyCategory.Elite))
                throw new InvalidOperationException("Swarm manager exceeded the elite cap.");

            for (int index = 0; index < 60; index++)
                manager.RegisterSpawn(EnemyCategory.Horde);
            if (manager.CanSpawnEnemy(EnemyCategory.Horde))
                throw new InvalidOperationException("Swarm manager exceeded the nearby horde cap.");
            AssertEqual(60, manager.ActiveNearbyHordeCount, "Tracked nearby horde units");

            for (int index = 0; index < 236; index++)
                manager.RegisterSpawn(EnemyCategory.Horde, isNearby: false);
            AssertEqual(300, manager.ActiveScreenUnitCount, "Tracked active screen units");
            if (manager.CanSpawnEnemy(EnemyCategory.Horde, isNearby: false))
                throw new InvalidOperationException("Swarm manager exceeded the total screen-unit cap.");
        }
        finally
        {
            manager.Free();
        }
    }

    private void TestSpecializedCatalogs()
    {
        var campaignData = new DataMasterLoader();
        campaignData.LoadAllGameSystems();
        SpecializedGameData data =
            new SpecializedDataMasterLoader().LoadAll(campaignData.Continent);
        AssertEqual(12, data.Arsenal.Weapons.Count, "Arsenal master weapon count");
        AssertEqual(10, data.Arsenal.Gadgets.Count, "Arsenal master gadget count");
        AssertEqual(10, data.Arsenal.Consumables.Count, "Arsenal master consumable count");
        AssertEqual(8, data.Arsenal.ArsArmor.Count, "Arsenal master armor count");
        if (!data.ArsenalCatalog.IsComplete ||
            !data.ArsenalCatalog.TryGet("weapon_kinetic_pulse_rifle", out _) ||
            !data.ArsenalCatalog.TryGet("weapon_directional_field_emitter", out _) ||
            !data.ArsenalCatalog.TryGet("gadget_distortion_beacon", out _) ||
            !data.ArsenalCatalog.TryGet("gadget_spectral_telemetry_module", out _) ||
            !data.ArsenalCatalog.TryGet("gadget_directional_field_emitter", out _) ||
            !data.ArsenalCatalog.TryGet("gadget_scout_sensor_drone", out _) ||
            !data.ArsenalCatalog.TryGet("gadget_stf_resupply_cache", out _) ||
            !data.ArsenalCatalog.TryGet("item_stf_cell_stimulant", out _) ||
            !data.ArsenalCatalog.TryGet("armor_rmm_swarm_dissipator", out _))
            throw new InvalidOperationException("The expanded arsenal entries did not resolve in their source catalogs.");
        AssertEqual(2, data.TacticalRadar.Routes.Count, "Tactical radar route count");
        AssertEqual(300, data.BreachDirectorRules.MaximumScreenUnits, "Configured swarm screen cap");
        AssertEqual(3.0f, data.FluidSwarm.CohesionSpeed, "Configured swarm cohesion speed");
    }

    private static void TestBreachDirector()
    {
        BreachDirective stable = BreachDirectorAI.CalculateDirective(0.8f);
        AssertEqual(1.25f, stable.SpawnPressureMultiplier, "Stable operator spawn multiplier");
        AssertEqual(56, stable.RecommendedNearbyHordeUnits, "Stable operator recommended density");
        if (stable.EnableSonicDistortion || stable.PhantomUiJitter != 0.0f)
            throw new InvalidOperationException("Stable operator incorrectly triggered distortion.");

        BreachDirective fractured = BreachDirectorAI.CalculateDirective(0.2f);
        AssertEqual(0.85f, fractured.SpawnPressureMultiplier, "Fractured operator spawn multiplier");
        AssertEqual(44, fractured.RecommendedNearbyHordeUnits, "Fractured operator recommended density");
        if (!fractured.EnableSonicDistortion || fractured.PhantomUiJitter <= 0.0f)
            throw new InvalidOperationException("Imaginary stability did not activate distortion.");

        BreachDirectorAI hystereticDirector = new();
        try
        {
            AssertEqual(
                1.25f,
                hystereticDirector.Evaluate(0.75f).SpawnPressureMultiplier,
                "High stability did not SET stable pressure.");
            AssertEqual(
                1.25f,
                hystereticDirector.Evaluate(0.50f).SpawnPressureMultiplier,
                "Stable pressure cleared at the inclusive lower hysteresis boundary.");
            AssertEqual(
                1.0f,
                hystereticDirector.Evaluate(0.49f).SpawnPressureMultiplier,
                "Stable pressure did not RESET below the lower hysteresis boundary.");
            AssertEqual(
                1.0f,
                hystereticDirector.Evaluate(0.74f).SpawnPressureMultiplier,
                "Stable pressure SET inside the hysteresis band.");
            AssertEqual(
                1.25f,
                hystereticDirector.Evaluate(0.75f).SpawnPressureMultiplier,
                "Stable pressure did not SET again at the upper hysteresis boundary.");
        }
        finally
        {
            hystereticDirector.Free();
        }
    }

    private void TestGravitationalLens()
    {
        BreachAnomalyEffects effects = BreachAnomalyEffects.Instance
            ?? throw new InvalidOperationException("Breach anomaly effects are not initialized.");
        Node3D boss = new() { Position = new Vector3(8.0f, 0.0f, 0.0f) };
        boss.AddToGroup(BreachAnomalyEffects.MythicBossGroup);
        AddChild(boss);

        effects._Process(1.0);
        if (!effects.IsGravitationalLensActive)
            throw new InvalidOperationException("A mythic boss did not activate the gravitational lens.");

        Vector3 direction = Vector3.Forward;
        Vector3 curvedDirection = effects.CurveProjectileDirection(
            Vector3.Zero, direction, 1.0f);
        if ((curvedDirection - direction).LengthSquared() <= 0.000001f)
            throw new InvalidOperationException("The active lens did not curve the projectile trajectory.");

        boss.RemoveFromGroup(BreachAnomalyEffects.MythicBossGroup);
        for (int index = 0; index < 10; index++)
            effects._Process(0.21);
        if (effects.IsGravitationalLensActive)
            throw new InvalidOperationException("The gravitational lens remained active without a mythic boss.");
        AssertEqual(0.0f, (effects.CurveProjectileDirection(
            Vector3.Zero, direction, 1.0f) - direction).Length(),
            "Projectile direction without an active lens");
    }

    private void TestSpectrumVisor()
    {
        BreachAnomalyEffects effects = BreachAnomalyEffects.Instance
            ?? throw new InvalidOperationException("Breach anomaly effects are not initialized.");
        PlayerController player = CreatePlayer(Vector3.Zero);
        player.SetMentalStability(1.0f);

        Node3D aberration = new() { Position = new Vector3(2.0f, 0.0f, 0.0f) };
        AddChild(aberration);
        effects.RegisterSpectralAberration(aberration);
        if (aberration.Visible)
            throw new InvalidOperationException("A hidden spectral aberration was visible before detection.");

        player._UnhandledInput(new InputEventKey
        {
            Pressed = true,
            PhysicalKeycode = Key.B
        });
        if (!aberration.Visible)
            throw new InvalidOperationException("The B key did not reveal a nearby spectral aberration.");

        effects._Process(1.0);
        if (player.MentalStability >= 1.0f)
            throw new InvalidOperationException("The active spectrum visor did not drain mental stability.");

        player._UnhandledInput(new InputEventKey
        {
            Pressed = true,
            PhysicalKeycode = Key.B
        });
        if (aberration.Visible)
            throw new InvalidOperationException("Disabling the spectrum visor did not hide the aberration.");
    }

    private static void TestPointLineShader()
    {
        PointLineShaderLibrary.WarmUp();
    }

    private void TestInternalWorkflow()
    {
        var engine = new InternalWorkflowEngine { Name = "WorkflowTestEngine" };
        AddChild(engine);
        bool actionExecuted = false;
        var trigger = new InternalWorkflowNode("test.trigger", InternalWorkflowNodeType.Trigger)
        {
            ExecutionLogic = _ => { }
        };
        var filter = new InternalWorkflowNode("test.filter", InternalWorkflowNodeType.Filter)
        {
            Filter = payload =>
                payload.TryGetValue("allow_action", out object? value) &&
                value is bool allowAction &&
                allowAction
        };
        var action = new InternalWorkflowNode("test.action", InternalWorkflowNodeType.Action)
        {
            ExecutionLogic = _ => actionExecuted = true
        };
        engine.RegisterNode(trigger);
        engine.RegisterNode(filter);
        engine.RegisterNode(action);
        trigger.NextNodeIds.Add(filter.NodeId);
        filter.NextNodeIds.Add(action.NodeId);

        engine.TriggerEvent("test.trigger", new Dictionary<string, object>
        {
            ["allow_action"] = false
        });
        if (actionExecuted)
            throw new InvalidOperationException("Workflow filter did not block the action.");

        engine.TriggerEvent("test.trigger", new Dictionary<string, object>
        {
            ["allow_action"] = true
        });
        if (!actionExecuted)
            throw new InvalidOperationException("Workflow did not execute the connected action.");
        AssertEqual(3, engine.RegisteredNodeCount, "Registered workflow node count");
    }

    private void TestTacticalLidar()
    {
        PlayerController player = CreatePlayer(Vector3.Zero);
        player._UnhandledInput(new InputEventAction
        {
            Action = "tactical_lidar",
            Pressed = true,
        });
        if (!player.TacticalLidarActive)
            throw new InvalidOperationException("The tactical_lidar action did not activate the player's scanner.");

        TacticalLidarScanner scanner = player.GetNode<TacticalLidarScanner>("TacticalLidarScanner");
        if (scanner.DetectedSurfaceCount <= 0)
            throw new InvalidOperationException("Tactical LIDAR did not render any detected surfaces.");

        player._UnhandledInput(new InputEventAction
        {
            Action = "tactical_lidar",
            Pressed = true,
        });
        if (player.TacticalLidarActive)
            throw new InvalidOperationException("The tactical_lidar action did not deactivate the scanner.");
    }

    private PlayerController CreatePlayer(Vector3 position, float maxHealth = 100.0f)
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn");
        if (playerScene.Instantiate() is not PlayerController player)
        {
            throw new InvalidOperationException("Player scene root must use PlayerController.");
        }

        player.Name = "Player";
        player.MaxHealth = maxHealth;
        player.Position = position;
        player.PopulationProfileId = "test-neutral";
        AddChild(player);
        return player;
    }

    private void RunTest(string name, Action test)
    {
        _testsRun++;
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

    private static void AssertEqual(string expected, string actual, string description)
    {
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{description}: expected '{expected}', got '{actual}'.");
        }
    }

    private static void AssertThrows<TException>(Action action) where TException : Exception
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
