using Godot;

namespace ConquerOfDarkness;

public partial class TacticalMechanicsTestRunner : Node
{
    private int _failures;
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
        Assert(InputMap.HasAction("crouch"), "The crouch input action is missing from the input map.");
        Input.ActionPress("crouch");
        await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        Assert(_player.IsCrouching, "Holding the crouch action did not crouch the player.");
        Assert(
            Mathf.IsEqualApprox(_player.CurrentMovementSpeed, _player.MoveSpeed * 0.5f),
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
            Mathf.IsEqualApprox(_player.CurrentMovementSpeed, _player.MoveSpeed),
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

        GD.Print($"Tactical mechanics tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases=10.");
        _destructible.Destroyed -= OnDestroyed;
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void OnDestroyed(Vector3 position)
    {
        _destroyedSignals++;
    }

    private void Assert(bool condition, string message)
    {
        if (!condition)
        {
            _failures++;
            GD.PushError(message);
        }
    }
}
