using Godot;
using ConquerOfDarkness.AI.Executors;

namespace ConquerOfDarkness;

public partial class TacticalMechanicsTestRunner : Node
{
    private int _failures;
    private int _assertions;
    private int _destroyedSignals;
    private PlayerController? _player;
    private Destructible? _destructible;

    public override async void _Ready()
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn");
        _player = playerScene.Instantiate<PlayerController>();
        AddChild(_player);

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

        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, 100.0f),
            "Destructible did not initialize at maximum health.");
        _destructible.ReceiveDamage(50.0f);
        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, 50.0f),
            "Destructible damage did not subtract health correctly.");
        _player.GetNode<WeaponController>(
            "CameraPivot/Camera3D/WeaponController").Fire(-camera.GlobalBasis.Z);
        Assert(Mathf.IsEqualApprox(_destructible.CurrentHealth, 26.0f),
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
