using System.Collections.Generic;
using Godot;
using ConquerOfDarkness.AI.Executors;
using Convergence.Binders;
using Convergence.Core;
using Convergence.Player;
using Sinerys.Combat;

namespace ConquerOfDarkness;

public partial class TacticalMechanicsTestRunner : Node
{
    private int _failures;
    private int _assertions;
    private int _destroyedSignals;
    private PlayerController? _player;
    private Destructible? _destructible;
    private AegisController? _aegis;

    public override async void _Ready()
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn");
        _player = playerScene.Instantiate<PlayerController>();
        AddChild(_player);

        TestPlayerInputBindings();
        TestCombatInputAdapter();
        TestMechaWeaponDecisionRules();

        var destructibleScene = GD.Load<PackedScene>("res://Scenes/Combat/Destructible.tscn");
        _destructible = destructibleScene.Instantiate<Destructible>();
        _destructible.MaxHealth = 200.0f;
        AddChild(_destructible);
        Camera3D camera = _player.GetNode<Camera3D>("CameraPivot/Camera3D");
        _destructible.GlobalPosition =
            camera.GlobalPosition + (-camera.GlobalBasis.Z * 5.0f);
        _destructible.Destroyed += OnDestroyed;

        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        float standingMovementSpeed = _player.CurrentMovementSpeed;
        Assert(InputMap.HasAction("crouch"), "The crouch input action is missing from the input map.");
        Input.ActionPress("crouch");
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(_player.IsCrouching, "Holding the crouch action did not crouch the player.");
        Assert(
            Mathf.IsEqualApprox(
                _player.CurrentMovementSpeed,
                standingMovementSpeed * _player.CrouchSpeedMultiplier),
            "Crouched movement speed is not reduced by 50%.");
        Assert(
            Mathf.IsEqualApprox(
                ((CapsuleShape3D)_player.GetNode<CollisionShape3D>("CollisionShape3D").Shape).Height,
                _player.CrouchHeight),
            "The player's collision capsule did not shrink while crouched.");

        Input.ActionRelease("crouch");
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(!_player.IsCrouching, "Releasing crouch did not restore standing.");
        Assert(
            Mathf.IsEqualApprox(_player.CurrentMovementSpeed, standingMovementSpeed),
            "Standing movement speed did not return to normal.");

        _destructible.GlobalPosition =
            camera.GlobalPosition + (-camera.GlobalBasis.Z * 5.0f);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, 200.0f),
            "Destructible did not initialize at maximum health.");
        _destructible.ReceiveDamage(50.0f);
        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, 150.0f),
            "Destructible damage did not subtract health correctly.");
        WeaponController weapon = _player.GetNode<WeaponController>(
            "CameraPivot/Camera3D/WeaponController");
        float expectedHealthAfterShot = _destructible.CurrentHealth - weapon.Damage;
        _player._UnhandledInput(new InputEventAction { Action = "fire", Pressed = true });
        _player._PhysicsProcess(1.0 / 60.0);
        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, expectedHealthAfterShot),
            "The fire action did not route through player input to the hitscan weapon.");
        expectedHealthAfterShot = _destructible.CurrentHealth - weapon.Damage;
        _player._UnhandledInput(new InputEventAction { Action = "attack", Pressed = true });
        _player._PhysicsProcess(1.0 / 60.0);
        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, expectedHealthAfterShot),
            "The attack alias did not route through player input to the hitscan weapon.");
        _destructible.ReceiveDamage(110.0f);
        Assert(_destructible.IsDestroyed, "Destructible was not marked destroyed at zero health.");
        Assert(_destroyedSignals == 1, "Destructible did not emit Destroyed exactly once.");
        Assert(
            _destructible.GetParent().GetNodeOrNull<DebrisPiece>("DebrisPiece") is not null,
            "Destruction did not spawn the configured debris scene.");

        await TestEnemyImpulseAndDeathDebris();
        await TestGrenadeFalloff();
        await TestProjectileGravity();
        await TestHarpoonInput();
        await TestParryInputAndRangedDamage();
        await TestAegisSyncInput();
        await TestSymbiosisTransformationAndFusion();
        await TestAegisPilotMovement();
        await TestAegisFusionCycle();
        Assert(
            ProjectSettings.GetSetting("physics/3d/physics_engine").AsString() == "Jolt Physics",
            "The project is not configured to use Jolt Physics.");

        GD.Print(
            $"Tactical mechanics tests: {(_failures == 0 ? "PASS" : "FAIL")}; checks={_assertions}.");
        _destructible.Destroyed -= OnDestroyed;
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async System.Threading.Tasks.Task TestEnemyImpulseAndDeathDebris()
    {
        var enemy = GD.Load<PackedScene>("res://Scenes/Enemies/Enemy.tscn")
            .Instantiate<EnemyController>();
        enemy.MaxHealth = 10.0f;
        enemy.KnockbackMass = 5.0f;
        enemy.DeathDebrisCount = 1;
        AddChild(enemy);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        enemy.ApplyImpulse(new Vector3(10.0f, 0.0f, 0.0f));
        Assert(Mathf.IsEqualApprox(enemy.Velocity.X, 2.0f),
            "Enemy impulse was not scaled by its effective mass.");

        int debrisBeforeDeath = GetTree().GetNodesInGroup("PhysicsDebris").Count;
        enemy.ApplyDamage(enemy.MaxHealth);
        Assert(
            GetTree().GetNodesInGroup("PhysicsDebris").Count > debrisBeforeDeath,
            "Enemy death did not spawn physical debris.");
    }

    private async System.Threading.Tasks.Task TestGrenadeFalloff()
    {
        PlayerController player = _player
            ?? throw new System.InvalidOperationException("The player test fixture was not initialized.");
        Destructible nearTarget = CreateGrenadeTarget(
            "NearGrenadeTarget",
            player.GlobalPosition + new Vector3(1.0f, 0.5f, 0.0f));
        Destructible farTarget = CreateGrenadeTarget(
            "FarGrenadeTarget",
            player.GlobalPosition + new Vector3(4.0f, 0.5f, 0.0f));
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        var grenade = new GrenadeSystem { MinimumTargets = 2 };
        AddChild(grenade);
        bool consumed = false;
        var context = new GambitExecutorContext(player, "physics-test-grenade")
        {
            NearbyEnemies = new Node3D[] { nearTarget, farTarget },
            GrenadeAvailable = true,
            GrenadeRadius = 5.0f,
            GrenadeDamage = 100.0f,
            ConsumeGrenade = () => consumed = true
        };

        Assert(grenade.TryExecute(context), "Grenade AoE did not find its physics targets.");
        Assert(consumed, "Grenade AoE did not consume the grenade.");
        Assert(
            nearTarget.CurrentHealth < farTarget.CurrentHealth &&
            farTarget.CurrentHealth < farTarget.MaxHealth,
            "Grenade damage did not decrease with target distance.");
    }

    private async System.Threading.Tasks.Task TestProjectileGravity()
    {
        var projectile = new ProjectileController
        {
            CollisionMask = 0,
            Speed = 1.0f
        };
        AddChild(projectile);
        projectile.Launch(Vector3.Forward);
        float initialHeight = projectile.GlobalPosition.Y;
        for (int frame = 0; frame < 5; frame++)
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        Assert(projectile.GlobalPosition.Y < initialHeight,
            "Projectile trajectory did not curve downward under gravity.");
        projectile.QueueFree();
    }

    private async System.Threading.Tasks.Task TestAegisFusionCycle()
    {
        PackedScene aegisScene = GD.Load<PackedScene>("res://Scenes/Entities/Aegis.tscn");
        AegisController? aegis = aegisScene.Instantiate<AegisController>();
        AddChild(aegis);
        PlayerController player = _player
            ?? throw new System.InvalidOperationException("The player test fixture was not initialized.");
        aegis.GlobalPosition = player.GlobalPosition;
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        Assert(!aegis.IsPiloted, "The A.E.G.I.S. fusion state did not start unfused.");

        aegis.GlobalPosition = player.GlobalPosition + Vector3.Right * 10.0f;
        Assert(
            !aegis.TryFusePilot(player),
            "The A.E.G.I.S. fusion accepted a pilot beyond the 4.5m range.");

        aegis.GlobalPosition = player.GlobalPosition;
        Assert(aegis.TryFusePilot(player), "The A.E.G.I.S. fusion rejected a pilot within the 4.5m range.");
        Assert(aegis.IsPiloted, "The A.E.G.I.S. fusion did not enter pilot mode.");

        Convergence.Binders.MechaWeaponHolsterBinder holster =
            aegis.GetNode<Convergence.Binders.MechaWeaponHolsterBinder>("MechaWeaponHolster");
        Node3D poseRoot = aegis.GetNode<Node3D>("VisualRoot");
        Vector3 omniPosePosition = poseRoot.Position;
        Vector3 omniPoseRotation = poseRoot.Rotation;
        Vector3 omniPoseScale = poseRoot.Scale;
        Assert(holster.IsActive, "The A.E.G.I.S. weapon holster did not initialize during fusion.");
        Assert(holster.CurrentPhase == MechaCombatPhase.Omni &&
               holster.CurrentBranch == MechaWeaponBranch.C &&
               holster.CurrentSocket == MechaWeaponSocket.Hands,
            "Pilot fusion did not route the weapon to the Omni hand socket.");
        Assert(aegis.GetNode<Node3D>("WeaponSockets/Back") is not null &&
               aegis.GetNode<Node3D>("WeaponSockets/Hands") is not null &&
               aegis.GetNode<Node3D>("WeaponSockets/Shoulders") is not null,
            "One or more A.E.G.I.S. weapon sockets are missing.");

        Destructible target = GD.Load<PackedScene>("res://Scenes/Combat/Destructible.tscn")
            .Instantiate<Destructible>();
        target.MaxHealth = 100.0f;
        AddChild(target);
        Camera3D aegisCamera = aegis.GetNode<Camera3D>("AegisCamera");
        target.GlobalPosition = aegisCamera.GlobalPosition - aegisCamera.GlobalBasis.Z * 6.0f;
        player._UnhandledInput(new InputEventAction { Action = "attack", Pressed = true });
        Assert(aegis.HasPendingPilotedWeaponFire,
            "The fused pilot's attack input did not queue A.E.G.I.S. fire.");
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(aegis.HasPendingPilotedWeaponFire,
            "The pending A.E.G.I.S. shot was lost before the weapon finished deploying.");
        float shotWaitSeconds = holster.DeploySeconds + aegis.WeaponCooldownRemaining + 0.1f;
        int shotWaitFrames = Mathf.Max(30, Mathf.CeilToInt(shotWaitSeconds * 60.0f) + 10);
        for (int frame = 0; frame < shotWaitFrames && target.CurrentHealth >= target.MaxHealth; frame++)
        {
            target.GlobalPosition = aegisCamera.GlobalPosition - aegisCamera.GlobalBasis.Z * 6.0f;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }

        Assert(aegis.IsWeaponEquipped,
            "The A.E.G.I.S. weapon did not become equipped after deployment.");
        Assert(!aegis.HasPendingPilotedWeaponFire,
            "The queued A.E.G.I.S. shot was not consumed once the weapon equipped.");
        Assert(target.CurrentHealth < target.MaxHealth,
            "A fire press during holster deployment was not buffered until the weapon equipped.");
        target.QueueFree();

        Assert(aegis.TryUnfusePilot(), "The A.E.G.I.S. pilot unfusion was rejected after fusion.");
        Assert(!aegis.IsPiloted, "The A.E.G.I.S. pilot unfusion did not release fusion.");
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(holster.CurrentPhase == MechaCombatPhase.Omni &&
               holster.CurrentSocket == MechaWeaponSocket.Back &&
               holster.CurrentState == MechaWeaponHolsterState.Stowing,
            "Pilot unfusion did not begin returning the weapon to the Omni back socket.");
        holster.SynapseProcess(holster.StowSeconds + 0.01, new GlobalTelemetry());
        Assert(holster.CurrentState == MechaWeaponHolsterState.Holstered &&
               !aegis.GetNode<Node3D>("HolsterWeapon").Visible,
            "The Omni return did not finish stowing the back-mounted weapon.");

        holster.SetCombatPhase(MechaCombatPhase.Unleashed, false, true);
        Assert(holster.CurrentPhase == MechaCombatPhase.Unleashed &&
               holster.CurrentBranch == MechaWeaponBranch.C &&
               holster.CurrentSocket == MechaWeaponSocket.Hands &&
               poseRoot.Position.Y < omniPosePosition.Y &&
               poseRoot.Rotation.X < omniPoseRotation.X &&
               poseRoot.Scale.X > omniPoseScale.X,
            "Unleashed threat posture did not select the animalistic hand socket.");
        holster.SynapseProcess(holster.DeploySeconds + 0.01, new GlobalTelemetry
        {
            CurrentTensionLevel = 0.60f
        });
        Assert(holster.CurrentState == MechaWeaponHolsterState.Equipped &&
               aegis.GetNode<Node3D>("HolsterWeapon").Position.IsEqualApprox(
                   aegis.GetNode<Node3D>("WeaponSockets/Hands").Position),
            "The Unleashed hand-socket transition did not complete at its cached anchor.");

        holster.SetCombatPhase(MechaCombatPhase.Unleashed, false, false);
        Assert(holster.CurrentBranch == MechaWeaponBranch.D &&
               holster.CurrentSocket == MechaWeaponSocket.Shoulders,
            "The Unleashed non-threat posture did not select the shoulder socket.");
        holster.SynapseProcess(holster.DeploySeconds + 0.01, new GlobalTelemetry());
        Assert(holster.CurrentState == MechaWeaponHolsterState.Equipped &&
               aegis.GetNode<Node3D>("HolsterWeapon").Position.IsEqualApprox(
                   aegis.GetNode<Node3D>("WeaponSockets/Shoulders").Position),
            "The Unleashed shoulder-socket transition did not complete at its cached anchor.");

        holster.SetCombatPhase(MechaCombatPhase.Omni, false, false);
        holster.SynapseProcess(holster.StowSeconds + 0.01, new GlobalTelemetry());
        Assert(holster.CurrentPhase == MechaCombatPhase.Omni &&
               holster.CurrentBranch == MechaWeaponBranch.F &&
               holster.CurrentSocket == MechaWeaponSocket.Back &&
               holster.CurrentState == MechaWeaponHolsterState.Holstered &&
               poseRoot.Position.IsEqualApprox(omniPosePosition) &&
               poseRoot.Rotation.IsEqualApprox(omniPoseRotation) &&
               poseRoot.Scale.IsEqualApprox(omniPoseScale),
            "Returning from Unleashed did not reorder the weapon to the Omni back socket.");

        holster.SynapseProcess(0.01, new GlobalTelemetry { CurrentTensionLevel = 0.60f });
        Assert(holster.CurrentBranch == MechaWeaponBranch.D &&
               holster.CurrentSocket == MechaWeaponSocket.Shoulders,
            "AIOrchestrator tension telemetry at 60% did not select the braced shoulder layout.");
        holster.SynapseProcess(holster.DeploySeconds + 0.01, new GlobalTelemetry
        {
            CurrentTensionLevel = 0.60f
        });
        Assert(holster.CurrentState == MechaWeaponHolsterState.Equipped,
            "The telemetry-driven shoulder deployment did not complete.");
        holster.SynapseProcess(0.01, new GlobalTelemetry());
        holster.SynapseProcess(holster.StowSeconds + 0.01, new GlobalTelemetry());
        Assert(holster.CurrentBranch == MechaWeaponBranch.F &&
               holster.CurrentState == MechaWeaponHolsterState.Holstered,
            "Clearing threat telemetry did not restore the idle Omni back layout.");

        aegis.TriggerRampageProtocol();
        Assert(holster.CurrentPhase == MechaCombatPhase.Unleashed,
            "Aegis rampage did not map to the Unleashed weapon phase.");
        aegis.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void TestMechaWeaponDecisionRules()
    {
        MechaWeaponDecision closeCombat = MechaWeaponHolsterBinder.EvaluateDecision(
            new MechaWeaponDecisionInput(true, true, true, false, true));
        Assert(closeCombat.A == 4 && closeCombat.B == 1 &&
               Mathf.IsEqualApprox(closeCombat.SupportRatio, 0.8f) &&
               closeCombat.Branch == MechaWeaponBranch.C,
            "Unleashed threat votes did not favor branch C at an 80% support ratio.");

        MechaWeaponDecision shoulderOnly = MechaWeaponHolsterBinder.EvaluateDecision(
            new MechaWeaponDecisionInput(true, true, false, false, true));
        Assert(shoulderOnly.A == 3 && shoulderOnly.B == 2 &&
               Mathf.IsEqualApprox(shoulderOnly.SupportRatio, MechaWeaponHolsterBinder.MinimumSupportRatio) &&
               shoulderOnly.Branch == MechaWeaponBranch.D &&
               shoulderOnly.AppliedRule == "R2",
            "Exactly 60% support did not pass the threshold and select branch D.");

        MechaWeaponDecision cTie = MechaWeaponHolsterBinder.EvaluateDecision(
            new MechaWeaponDecisionInput(true, true, true, false, true));
        Assert(cTie.Branch == MechaWeaponBranch.C &&
               cTie.AppliedRule.Contains("R1") &&
               cTie.AppliedRule.Contains("tie C>D"),
            "A C/D score tie did not resolve with the required C-first priority.");

        MechaWeaponDecision dTie = MechaWeaponHolsterBinder.EvaluateDecision(
            new MechaWeaponDecisionInput(false, false, true, true, true));
        Assert(dTie.A == 3 && dTie.SupportRatio >= MechaWeaponHolsterBinder.MinimumSupportRatio &&
               dTie.Branch == MechaWeaponBranch.D &&
               dTie.AppliedRule.Contains("R4/R5") &&
               dTie.AppliedRule.Contains("tie D>F"),
            "A D/F score tie at the threshold did not resolve with D before F.");

        MechaWeaponDecision pilotedHands = MechaWeaponHolsterBinder.EvaluateDecision(
            new MechaWeaponDecisionInput(false, true, false, true, true));
        Assert(pilotedHands.SupportRatio >= MechaWeaponHolsterBinder.MinimumSupportRatio &&
               pilotedHands.Branch == MechaWeaponBranch.C &&
               pilotedHands.AppliedRule == "R3",
            "The piloted-hand rule did not independently select branch C.");

        MechaWeaponDecision fallback = MechaWeaponHolsterBinder.EvaluateDecision(
            new MechaWeaponDecisionInput(false, false, false, false, false));
        Assert(fallback.A == 0 && fallback.B == 5 && fallback.SupportRatio < 0.60f &&
               fallback.Branch == MechaWeaponBranch.F &&
               fallback.AppliedRule == "Threshold fallback below 60%.",
            "Support below 60% did not deterministically fall back to branch F.");
    }

    private async System.Threading.Tasks.Task TestParryInputAndRangedDamage()
    {
        PlayerController player = _player
            ?? throw new System.InvalidOperationException("The player test fixture was not initialized.");
        Camera3D camera = player.GetNode<Camera3D>("CameraPivot/Camera3D");
        EnemyController enemy = GD.Load<PackedScene>("res://Scenes/Enemies/Enemy.tscn")
            .Instantiate<EnemyController>();
        AddChild(enemy);
        enemy.GlobalPosition = player.GlobalPosition + Vector3.Back * 8.0f;

        HitscanWeaponController weapon = new() { Damage = 10.0f };
        enemy.AddChild(weapon);
        weapon.GlobalPosition = camera.GlobalPosition + Vector3.Back * 8.0f;
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        float playerHealth = player.Health;
        float enemyHealth = enemy.CurrentHealth;
        player._UnhandledInput(new InputEventAction { Action = "parry", Pressed = true });
        Assert(player.IsParrying, "Pressing the parry action did not open the parry window.");
        weapon.Fire(Vector3.Forward);
        Assert(Mathf.IsEqualApprox(player.Health, playerHealth),
            "A ranged enemy hit bypassed the active parry window.");
        Assert(enemy.CurrentHealth < enemyHealth,
            "A successful ranged parry did not counter-damage its attacker.");
        Assert(!player.IsParrying, "A successful ranged parry did not consume its parry window.");

        float playerHealthBeforeProjectile = player.Health;
        float enemyHealthBeforeProjectile = enemy.CurrentHealth;
        player._UnhandledInput(new InputEventAction { Action = "parry", Pressed = true });
        var projectile = new ProjectileController { Damage = 10.0f };
        AddChild(projectile);
        projectile.GlobalPosition = camera.GlobalPosition + Vector3.Back * 5.0f;
        projectile.SetOwnerRid(enemy.GetRid());
        projectile.SetOwnerNode(enemy);
        projectile.Launch(Vector3.Forward);

        for (int frame = 0; frame < 30 && player.IsParrying; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (!Mathf.IsEqualApprox(player.Health, playerHealthBeforeProjectile))
                break;
        }

        Assert(Mathf.IsEqualApprox(player.Health, playerHealthBeforeProjectile),
            "A projectile with a valid enemy source bypassed the active parry window.");
        Assert(enemy.CurrentHealth < enemyHealthBeforeProjectile,
            "Projectile source context did not reach the parry counter.");
        Assert(!player.IsParrying,
            "A projectile parry did not consume the active parry window.");
        if (GodotObject.IsInstanceValid(projectile))
            projectile.QueueFree();

        enemy.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async System.Threading.Tasks.Task TestHarpoonInput()
    {
        PlayerController player = _player
            ?? throw new System.InvalidOperationException("The player test fixture was not initialized.");
        Camera3D camera = player.GetNode<Camera3D>("CameraPivot/Camera3D");
        EnemyController enemy = GD.Load<PackedScene>("res://Scenes/Enemies/Enemy.tscn")
            .Instantiate<EnemyController>();
        AddChild(enemy);
        enemy.GlobalPosition = camera.GlobalPosition - camera.GlobalBasis.Z * 3.0f;
        enemy.GlobalPosition += Vector3.Down * 0.85f;
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        float enemyHealth = enemy.CurrentHealth;
        player._UnhandledInput(new InputEventAction { Action = "harpoon", Pressed = true });
        Assert(enemy.CurrentHealth < enemyHealth,
            "The harpoon action did not fire through the player input route.");

        PlayerController.HarpoonMode expectedMode =
            (PlayerController.HarpoonMode)(((int)player.CurrentHarpoonMode + 1) % 3);
        player._UnhandledInput(new InputEventAction { Action = "harpoon_mode", Pressed = true });
        Assert(player.CurrentHarpoonMode == expectedMode,
            "The harpoon mode action did not route through the player input adapter.");

        enemy.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private async System.Threading.Tasks.Task TestAegisPilotMovement()
    {
        PlayerController player = _player
            ?? throw new System.InvalidOperationException("The player test fixture was not initialized.");
        AegisController aegis = GD.Load<PackedScene>("res://Scenes/Entities/Aegis.tscn")
            .Instantiate<AegisController>();
        AddChild(aegis);
        aegis.GlobalPosition = player.GlobalPosition;
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        Assert(aegis.TryFusePilot(player), "The movement test could not fuse its pilot.");
        Vector3 startPosition = aegis.GlobalPosition;
        float startYaw = aegis.GlobalRotation.Y;
        Input.ActionPress("move_forward");
        try
        {
            for (int frame = 0; frame < 5; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        finally
        {
            Input.ActionRelease("move_forward");
        }

        Assert(aegis.GlobalPosition.Z < startPosition.Z - 0.1f,
            "Holding forward did not move the piloted A.E.G.I.S. forward.");
        Assert(Mathf.IsEqualApprox(aegis.GlobalRotation.Y, startYaw),
            "Forward movement rotated the piloted A.E.G.I.S. and altered subsequent input direction.");
        Assert(aegis.TryUnfusePilot(), "The movement test could not release its pilot.");

        aegis.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(player.IsPhysicsProcessing(),
            "The player physics loop did not resume after leaving A.E.G.I.S.");
        player.GlobalPosition = new Vector3(40.0f, 10.0f, 40.0f);
        Vector3 playerStartPosition = player.GlobalPosition;
        Input.ActionPress("move_right");
        try
        {
            for (int frame = 0; frame < 5; frame++)
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
        finally
        {
            Input.ActionRelease("move_right");
        }

        Vector3 playerMovement = player.GlobalPosition - playerStartPosition;
        playerMovement.Y = 0.0f;
        Assert(playerMovement.Length() > 0.1f,
            "The player did not regain movement input after leaving A.E.G.I.S.");
    }

    private async System.Threading.Tasks.Task TestSymbiosisTransformationAndFusion()
    {
        PlayerController player = _player
            ?? throw new System.InvalidOperationException("The player test fixture was not initialized.");
        SymbiosisController symbiosis = player.GetNode<SymbiosisController>("SymbiosisController");
        CollisionShape3D collision = player.GetNode<CollisionShape3D>("CollisionShape3D");
        CapsuleShape3D capsule = collision.Shape as CapsuleShape3D
            ?? throw new System.InvalidOperationException("The player collision is not capsule-shaped.");
        Node3D formVisual = player.GetNode<Node3D>("SymbiosisVisual");
        float baseRadius = capsule.Radius;
        float baseHeight = capsule.Height;
        Vector3 baseCollisionPosition = collision.Position;
        float baseStandHeight = player.StandHeight;
        float baseCrouchHeight = player.CrouchHeight;
        FormState[] expectedStates =
        {
            FormState.AegisLight,
            FormState.AegisMedium,
            FormState.AegisHeavy,
            FormState.PilotHuman
        };

        foreach (FormState expectedState in expectedStates)
        {
            SimulateTransformPress(player);
            Assert(symbiosis.CurrentState == expectedState,
                $"T did not transition to {expectedState}.");
            if (expectedState == FormState.PilotHuman)
                Assert(formVisual.Visible,
                    "The A.E.G.I.S. visual disappeared before its retraction animation.");

            for (int frame = 0; frame < 8; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                Assert(Mathf.IsEqualApprox(formVisual.Position.Y, formVisual.Scale.Y, 0.01f),
                    $"The {expectedState} visual lost its ground anchor during transformation.");
            }

            Assert(Mathf.IsEqualApprox(capsule.Radius, baseRadius) &&
                   Mathf.IsEqualApprox(capsule.Height, baseHeight) &&
                   collision.Position.IsEqualApprox(baseCollisionPosition),
                $"Transforming to {expectedState} changed the player collision capsule.");
            Assert(Mathf.IsEqualApprox(player.StandHeight, baseStandHeight) &&
                   Mathf.IsEqualApprox(player.CrouchHeight, baseCrouchHeight),
                $"Transforming to {expectedState} changed the standing or crouch dimensions.");
        }

        await ToSignal(GetTree().CreateTimer(symbiosis.FusionEffectSeconds), SceneTreeTimer.SignalName.Timeout);
        Assert(!formVisual.Visible, "Returning to PilotHuman did not retract the A.E.G.I.S. visual.");

        Assert(player.SetCrouching(true),
            "The player could not crouch before a form change.");
        Assert(player.IsCrouching, "Crouch did not activate before a form change.");
        float crouchedCapsuleHeight = capsule.Height;
        Vector3 crouchedCollisionPosition = collision.Position;
        SimulateTransformPress(player);
        Assert(symbiosis.CurrentState == FormState.AegisLight &&
               Mathf.IsEqualApprox(capsule.Height, crouchedCapsuleHeight) &&
               collision.Position.IsEqualApprox(crouchedCollisionPosition),
            "T changed the crouch collision capsule.");
        Assert(player.SetCrouching(false),
            "The player could not stand after testing crouch collision.");
        SimulateTransformPress(player);
        SimulateTransformPress(player);
        SimulateTransformPress(player);
        await ToSignal(GetTree().CreateTimer(symbiosis.FusionEffectSeconds), SceneTreeTimer.SignalName.Timeout);

        bool wasProcessing = player.IsProcessing();
        player.SetProcess(false);
        try
        {
            SimulateAegisSyncPress(player);
            Assert(player.HasPendingAegisSyncTap, "A single Z did not start its confirmation window.");
            SimulateTransformPress(player);
            Assert(symbiosis.CurrentState == FormState.AegisLight && player.HasPendingAegisSyncTap,
                "T did not transform independently while a single Z was pending.");
            player.AdvanceAegisSyncWindow(0.3);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            AegisController aegis = GetTree().GetFirstNodeInGroup("Aegis") as AegisController
                ?? throw new System.InvalidOperationException("A single Z did not deploy A.E.G.I.S.");

            SimulateAegisSyncPress(player);
            player.AdvanceAegisSyncWindow(0.1);
            SimulateAegisSyncPress(player);
            Assert(aegis.IsPiloted, "ZZ did not fuse while the player was transformed.");
            SimulateTransformPress(player);
            Assert(symbiosis.CurrentState == FormState.AegisMedium &&
                   aegis.CurrentPilotPresetState == FormState.AegisMedium &&
                   aegis.CurrentPilotPresetName == "Medio",
                "T cycled the A.E.G.I.S. preset while its pilot was fused.");

            SimulateAegisSyncPress(player);
            player.AdvanceAegisSyncWindow(0.1);
            SimulateAegisSyncPress(player);
            Assert(!aegis.IsPiloted, "ZZ did not unfuse the transformed pilot.");
            Assert(symbiosis.CurrentState == FormState.AegisMedium &&
                   aegis.CurrentPilotPresetState == FormState.AegisMedium &&
                   !collision.Disabled,
                "Unfusion did not restore the transformed pilot and its collision.");

            SimulateTransformPress(player);
            Assert(symbiosis.CurrentState == FormState.AegisHeavy,
                "T did not resume form cycling after unfusion.");
            SimulateTransformPress(player);
            Assert(symbiosis.CurrentState == FormState.PilotHuman,
                "T did not restore PilotHuman mode after unfusion.");
            Assert(aegis.CurrentPilotPresetState == FormState.PilotHuman,
                "The assigned A.E.G.I.S. did not track the pilot's PilotHuman state.");

            SimulateAegisSyncPress(player);
            player.AdvanceAegisSyncWindow(0.1);
            SimulateAegisSyncPress(player);
            Assert(aegis.IsPiloted &&
                   aegis.CurrentPilotPresetState == FormState.PilotHuman,
                "A.E.G.I.S. did not preserve the PilotHuman state on fusion.");
            SimulateTransformPress(player);
            Assert(symbiosis.CurrentState == FormState.AegisLight &&
                   aegis.CurrentPilotPresetState == FormState.AegisLight &&
                   aegis.CurrentPilotPresetName == "Liviano",
                "T did not enter and synchronize the first A.E.G.I.S. preset from PilotHuman.");
            Assert(!formVisual.Visible,
                "Cycling a preset while fused exposed the A.E.G.I.S. visual in first person.");

            SimulateAegisSyncPress(player);
            player.AdvanceAegisSyncWindow(0.1);
            SimulateAegisSyncPress(player);
            Assert(!aegis.IsPiloted && symbiosis.CurrentState == FormState.AegisLight,
                "Unfusing after preset selection did not preserve the selected pilot form.");
            aegis.QueueFree();
        }
        finally
        {
            player.SetProcess(wasProcessing);
        }

        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(GetTree().CreateTimer(symbiosis.FusionEffectSeconds), SceneTreeTimer.SignalName.Timeout);
    }

    private static void SimulateTransformPress(PlayerController player)
    {
        player._UnhandledInput(new InputEventAction { Action = "transform", Pressed = true });
    }

    private void TestPlayerInputBindings()
    {
        UserSettingsManager settings = UserSettingsManager.Instance;
        string[] actions =
        {
            "move_forward", "move_back", "move_left", "move_right", "jump", "parry", "crouch",
            "transform", "aegis_sync", "harpoon", "harpoon_mode", "spectrum_visor", "cycle_mutagen",
            "interact", "pause", "open_gallery", "dodge", "camera_cycle", "tactical_camera",
            "medkit", "armor_patch", "tactical_lidar", "shelter_menu"
        };
        var boundKeys = new HashSet<Key>();
        foreach (string action in actions)
        {
            Assert(InputMap.HasAction(action), $"The '{action}' input action is missing.");
            Key key = settings.GetKeyBinding(action);
            Assert(boundKeys.Add(key), $"The '{action}' key binding overlaps another player action.");

            bool mapped = false;
            foreach (InputEvent inputEvent in InputMap.ActionGetEvents(action))
            {
                if (inputEvent is InputEventKey keyEvent && keyEvent.PhysicalKeycode == key)
                {
                    mapped = true;
                    break;
                }
            }
            Assert(mapped, $"The '{action}' Input Map event does not match its saved key binding.");
        }

        Key jumpKey = settings.GetKeyBinding("jump");
        bool duplicateRejected = false;
        try
        {
            settings.SetKeyBinding("jump", settings.GetKeyBinding("move_forward"));
        }
        catch (System.InvalidOperationException)
        {
            duplicateRejected = true;
        }

        Assert(duplicateRejected, "A duplicate key binding was accepted.");
        Assert(settings.GetKeyBinding("jump") == jumpKey, "Rejecting a duplicate changed the jump binding.");
    }

    private void TestCombatInputAdapter()
    {
        PlayerController player = _player
            ?? throw new System.InvalidOperationException("The player test fixture was not initialized.");

        Assert(
            PlayerCombatInputAdapter.Translate(
                new InputEventAction { Action = "fire", Pressed = true },
                player.HarpoonAction,
                player.HarpoonModeAction,
                player.ParryAction) == PlayerCombatInputIntent.Fire,
            "The fire action did not translate to a typed combat intent.");
        Assert(
            PlayerCombatInputAdapter.Translate(
                new InputEventAction { Action = "attack", Pressed = true },
                player.HarpoonAction,
                player.HarpoonModeAction,
                player.ParryAction) == PlayerCombatInputIntent.Fire,
            "The attack alias did not translate to the fire intent.");
        Assert(
            PlayerCombatInputAdapter.Translate(
                new InputEventAction { Action = "harpoon", Pressed = true },
                player.HarpoonAction,
                player.HarpoonModeAction,
                player.ParryAction) == PlayerCombatInputIntent.Harpoon,
            "The harpoon action did not translate to a typed combat intent.");
        Assert(
            PlayerCombatInputAdapter.Translate(
                new InputEventAction { Action = "harpoon_mode", Pressed = true },
                player.HarpoonAction,
                player.HarpoonModeAction,
                player.ParryAction) == PlayerCombatInputIntent.CycleHarpoonMode,
            "The harpoon mode action did not translate to a typed combat intent.");
        Assert(
            PlayerCombatInputAdapter.Translate(
                new InputEventAction { Action = "parry", Pressed = true },
                player.HarpoonAction,
                player.HarpoonModeAction,
                player.ParryAction) == PlayerCombatInputIntent.Parry,
            "The parry action did not translate to a typed combat intent.");
        Assert(
            PlayerCombatInputAdapter.Translate(
                new InputEventAction { Action = "fire", Pressed = false },
                player.HarpoonAction,
                player.HarpoonModeAction,
                player.ParryAction) == PlayerCombatInputIntent.None,
            "A released combat action produced an input intent.");
        Assert(
            PlayerCombatInputAdapter.Translate(
                new InputEventAction { Action = "move_forward", Pressed = true },
                player.HarpoonAction,
                player.HarpoonModeAction,
                player.ParryAction) == PlayerCombatInputIntent.None,
            "A non-combat action produced a combat intent.");
    }

    private async System.Threading.Tasks.Task TestAegisSyncInput()
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn");
        PlayerController player = playerScene.Instantiate<PlayerController>();
        AddChild(player);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        player.SetProcess(false);

        int aegisCount = GetTree().GetNodesInGroup("Aegis").Count;
        SimulateAegisSyncPress(player);
        Assert(player.HasPendingAegisSyncTap, "A single Z did not start its confirmation window.");
        Assert(
            GetTree().GetNodesInGroup("Aegis").Count == aegisCount,
            "A single Z deployed A.E.G.I.S. before the confirmation window expired.");

        player.AdvanceAegisSyncWindow(0.1);
        SimulateAegisSyncPress(player);
        Assert(!player.HasPendingAegisSyncTap, "ZZ did not cancel its pending single-tap action.");
        Assert(
            GetTree().GetNodesInGroup("Aegis").Count == aegisCount,
            "ZZ without a deployed frame caused an accidental deployment.");

        SimulateAegisSyncPress(player);
        player.AdvanceAegisSyncWindow(0.3);
        Assert(!player.HasPendingAegisSyncTap, "The single-tap window did not expire.");
        Assert(
            GetTree().GetNodesInGroup("Aegis").Count == aegisCount + 1,
            "A confirmed single Z did not deploy A.E.G.I.S.");

        AegisController aegis = GetTree().GetFirstNodeInGroup("Aegis") as AegisController
            ?? throw new System.InvalidOperationException("The single-tap test did not create an A.E.G.I.S. frame.");
        var foreignPilot = playerScene.Instantiate<PlayerController>();
        AddChild(foreignPilot);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(!aegis.TryFusePilot(foreignPilot), "A.E.G.I.S. accepted a different assigned pilot.");
        foreignPilot.QueueFree();

        Vector3 nearbyAegisPosition = aegis.GlobalPosition;
        aegis.GlobalPosition = player.GlobalPosition + Vector3.Right * 10.0f;
        SimulateAegisSyncPress(player);
        player.AdvanceAegisSyncWindow(0.1);
        SimulateAegisSyncPress(player);
        Assert(!aegis.IsPiloted, "ZZ fused with A.E.G.I.S. outside the 4.5m range.");
        Assert(
            GetTree().GetNodesInGroup("Aegis").Count == aegisCount + 1,
            "An out-of-range ZZ triggered an accidental deployment.");
        aegis.GlobalPosition = nearbyAegisPosition;

        SimulateAegisSyncPress(player);
        player.AdvanceAegisSyncWindow(0.3);
        Assert(!aegis.IsPiloted, "A single Z fused instead of calling or regrouping A.E.G.I.S.");
        Assert(
            aegis.CurrentCoreGambit == GambitAction.AegisRegroup,
            "A single Z near A.E.G.I.S. did not request regroup.");

        SimulateAegisSyncPress(player);
        player.AdvanceAegisSyncWindow(0.1);
        SimulateAegisSyncPress(player);
        Assert(aegis.IsPiloted, "ZZ did not fuse with the nearby A.E.G.I.S.");

        SimulateAegisSyncPress(player);
        player.AdvanceAegisSyncWindow(0.1);
        SimulateAegisSyncPress(player);
        Assert(!aegis.IsPiloted, "ZZ did not unfuse the assigned pilot.");

        GambitAction gambitBeforeCancel = aegis.CurrentCoreGambit;
        SimulateAegisSyncPress(player);
        player.CancelPendingAegisSync();
        player.AdvanceAegisSyncWindow(0.2);
        Assert(!player.HasPendingAegisSyncTap, "Explicit action cancellation left a pending Z.");
        Assert(
            aegis.CurrentCoreGambit == gambitBeforeCancel,
            "A canceled single Z executed after its window.");

        SimulateAegisSyncPress(player);
        player._UnhandledInput(new InputEventAction { Action = "pause", Pressed = true });
        Assert(!player.HasPendingAegisSyncTap, "The cancel/pause action did not clear pending Z.");
        player.AdvanceAegisSyncWindow(0.2);
        Assert(
            aegis.CurrentCoreGambit == gambitBeforeCancel,
            "The cancel/pause action allowed a pending single Z to execute.");

        SimulateAegisSyncPress(player);
        aegis.ApplyDamage(aegis.MaxHp * 1000.0f);
        Assert(aegis.IsDefeated && aegis.IsRampage, "The A.E.G.I.S. defeat did not enter rampage state.");
        Assert(!player.HasPendingAegisSyncTap, "A.E.G.I.S. defeat did not cancel pending Z.");
        player.AdvanceAegisSyncWindow(0.2);
        Assert(
            GetTree().GetNodesInGroup("Aegis").Count == aegisCount + 1,
            "A pending single Z executed after A.E.G.I.S. entered rampage.");

        var exitingPlayer = playerScene.Instantiate<PlayerController>();
        AddChild(exitingPlayer);
        SimulateAegisSyncPress(exitingPlayer);
        Assert(exitingPlayer.HasPendingAegisSyncTap, "The exit-tree test did not create a pending Z.");
        RemoveChild(exitingPlayer);
        Assert(!exitingPlayer.HasPendingAegisSyncTap, "_ExitTree did not cancel pending Z.");
        exitingPlayer.Free();

        player.QueueFree();
        aegis.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private static void SimulateAegisSyncPress(PlayerController player)
    {
        Key key = UserSettingsManager.Instance.GetKeyBinding("aegis_sync");
        player._UnhandledInput(new InputEventKey { PhysicalKeycode = key, Pressed = true });
    }

    private Destructible CreateGrenadeTarget(string nodeName, Vector3 position)
    {
        Destructible target = GD.Load<PackedScene>("res://Scenes/Combat/Destructible.tscn")
            .Instantiate<Destructible>();
        target.Name = nodeName;
        target.MaxHealth = 100.0f;
        target.AddToGroup("Enemies");
        AddChild(target);
        target.GlobalPosition = position;
        return target;
    }

    private void OnDestroyed(Vector3 position)
    {
        _destroyedSignals++;
    }

    private void Assert(bool condition, string message)
    {
        _assertions++;
        if (!condition)
        {
            _failures++;
            GD.PushError(message);
        }
    }
}
