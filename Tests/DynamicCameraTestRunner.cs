using System;
using Godot;

namespace ConquerOfDarkness;

public partial class DynamicCameraTestRunner : Node
{
    private int _failures;

    public override void _Ready()
    {
        RunTest("Player scene includes a configured third-person camera", TestCameraSetup);
        RunTest("FPS camera is active by default", TestFirstPersonDefault);
        RunTest("V activates the third-person camera", TestSwitchToThirdPerson);
        RunTest("V switches back to the FPS camera", TestSwitchBackToFirstPerson);

        GD.Print($"Dynamic camera tests: {4 - _failures}/4 passed.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestCameraSetup()
    {
        PlayerController player = GetOrCreatePlayer();
        DynamicCamera3D dynamicCamera = player.GetNode<DynamicCamera3D>("DynamicCamera3D");
        SpringArm3D springArm = dynamicCamera.GetNode<SpringArm3D>("SpringArm3D");

        Assert(dynamicCamera.Camera is not null, "Third-person Camera3D was not resolved.");
        AssertEqual(4.0f, springArm.SpringLength, "Third-person spring-arm distance");
    }

    private void TestFirstPersonDefault()
    {
        PlayerController player = GetOrCreatePlayer();
        Camera3D firstPersonCamera = player.GetNode<Camera3D>("CameraPivot/Camera3D");
        Assert(firstPersonCamera.Current, "FPS camera should be current at startup.");
    }

    private void TestSwitchToThirdPerson()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent());
        Camera3D thirdPersonCamera = player
            .GetNode<DynamicCamera3D>("DynamicCamera3D")
            .Camera ?? throw new InvalidOperationException("Third-person camera is missing.");
        Assert(thirdPersonCamera.Current, "V did not activate the third-person camera.");
    }

    private void TestSwitchBackToFirstPerson()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent());
        Camera3D firstPersonCamera = player.GetNode<Camera3D>("CameraPivot/Camera3D");
        Assert(firstPersonCamera.Current, "Second V press did not restore the FPS camera.");
    }

    private PlayerController GetOrCreatePlayer()
    {
        PlayerController? existing = GetNodeOrNull<PlayerController>("Player");
        if (existing is not null)
        {
            return existing;
        }

        PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn");
        if (playerScene.Instantiate() is not PlayerController player)
        {
            throw new InvalidOperationException("Player scene root must use PlayerController.");
        }

        player.Name = "Player";
        AddChild(player);
        return player;
    }

    private static InputEventKey CreateToggleKeyEvent()
    {
        return new InputEventKey
        {
            Keycode = Key.V,
            Pressed = true
        };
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

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertEqual(float expected, float actual, string description)
    {
        if (Mathf.Abs(expected - actual) > 0.0001f)
        {
            throw new InvalidOperationException(
                $"{description}: expected {expected}, got {actual}.");
        }
    }
}
