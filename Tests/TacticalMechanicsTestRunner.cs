using System.Collections.Generic;
using Godot;
using ConquerOfDarkness.AI.Executors;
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

        var destructibleScene = GD.Load<PackedScene>("res://Scenes/Combat/Destructible.tscn");
        _destructible = destructibleScene.Instantiate<Destructible>();
        AddChild(_destructible);
        Camera3D camera = _player.GetNode<Camera3D>("CameraPivot/Camera3D");
        _destructible.GlobalPosition =
            camera.GlobalPosition + (-camera.GlobalBasis.Z * 5.0f);
        _destructible.MaxHealth = 100.0f;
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
        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, 100.0f),
            "Destructible did not initialize at maximum health.");
        _destructible.ReceiveDamage(50.0f);
        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, 50.0f),
            "Destructible damage did not subtract health correctly.");
        WeaponController weapon = _player.GetNode<WeaponController>(
            "CameraPivot/Camera3D/WeaponController");
        float expectedHealthAfterShot = _destructible.CurrentHealth - weapon.Damage;
        weapon.Fire(-camera.GlobalBasis.Z);
        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, expectedHealthAfterShot),
            "Hitscan weapon did not route damage to the destructible receiver.");
        _destructible.ReceiveDamage(60.0f);
        Assert(_destructible.IsDestroyed, "Destructible was not marked destroyed at zero health.");
        Assert(_destroyedSignals == 1, "Destructible did not emit Destroyed exactly once.");
        Assert(
            _destructible.GetParent().GetNodeOrNull<DebrisPiece>("DebrisPiece") is not null,
            "Destruction did not spawn the configured debris scene.");

        await TestEnemyImpulseAndDeathDebris();
        await TestGrenadeFalloff();
        await TestProjectileGravity();
        await TestAegisSyncInput();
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

        Convergence.Binders.MechaWeaponHolsterBinder? holster =
            aegis.GetNodeOrNull<Convergence.Binders.MechaWeaponHolsterBinder>("MechaWeaponHolster");
        Assert(
            holster is not null && holster.IsActive,
            "The A.E.G.I.S. weapon holster did not initialize during fusion.");

        Assert(aegis.TryUnfusePilot(), "The A.E.G.I.S. pilot unfusion was rejected after fusion.");
        Assert(!aegis.IsPiloted, "The A.E.G.I.S. pilot unfusion did not release fusion.");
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

        aegis.QueueFree();
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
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

    private async System.Threading.Tasks.Task TestAegisSyncInput()
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn");
        PlayerController player = playerScene.Instantiate<PlayerController>();
        AddChild(player);
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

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
        player.AdvanceAegisSyncWindow(0.2);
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
        player.AdvanceAegisSyncWindow(0.2);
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
