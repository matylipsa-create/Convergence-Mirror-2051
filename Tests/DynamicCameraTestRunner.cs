using System;
using Godot;
using Sinerys.Visuals;

namespace ConquerOfDarkness;

public partial class DynamicCameraTestRunner : Node
{
    private int _failures;

    public override void _Ready()
    {
        RunTest("Player scene includes a configured third-person camera", TestCameraSetup);
        RunTest("FPS camera is active by default", TestFirstPersonDefault);
        RunTest("Forward input moves toward negative Z", TestForwardMovementDirection);
        RunTest("V switches from FPS to shoulder camera", TestSwitchToShoulderCamera);
        RunTest("V switches from shoulder to isometric camera", TestSwitchToIsometricCamera);
        RunTest("V cycles from isometric back to FPS", TestCycleBackToFirstPerson);
        RunTest("C activates the tactical camera", TestSwitchToTacticalCamera);
        RunTest("C switches back to the FPS camera", TestSwitchBackFromTacticalCamera);

        GD.Print($"Dynamic camera tests: {8 - _failures}/8 passed.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestCameraSetup()
    {
        PlayerController player = GetOrCreatePlayer();
        DynamicCamera3D dynamicCamera = player.GetNode<DynamicCamera3D>("DynamicCamera3D");
        SpringArm3D springArm = dynamicCamera.GetNode<SpringArm3D>("SpringArm3D");

        Assert(dynamicCamera.Camera is not null, "Third-person Camera3D was not resolved.");
        AssertEqual(4.0f, springArm.SpringLength, "Third-person spring-arm distance");
        Assert(dynamicCamera.CameraOffset.X != 0.0f,
            "Third-person camera must have a shoulder offset.");
        TacticalCamera tacticalCamera = player.GetNode<TacticalCamera>("TacticalCamera3D");
        Assert(tacticalCamera.TargetOffset.X != 0.0f && tacticalCamera.TargetOffset.Z > 0.0f,
            "Tactical camera must use an elevated diagonal offset for isometric framing.");
    }

    private void TestFirstPersonDefault()
    {
        PlayerController player = GetOrCreatePlayer();
        Camera3D firstPersonCamera = player.GetNode<Camera3D>("CameraPivot/Camera3D");
        Assert(firstPersonCamera.Current, "FPS camera should be current at startup.");
    }

    private void TestForwardMovementDirection()
    {
        PlayerController player = GetOrCreatePlayer();
        Vector3 direction = player.GetMovementDirection(new Vector2(0.0f, -1.0f));
        Vector3 expectedForward = -player.GlobalBasis.Z;
        Assert(direction.Dot(expectedForward) > 0.999f,
            "move_forward must move along the player's forward (-Z) direction.");
    }

    private void TestSwitchToShoulderCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent());
        Camera3D thirdPersonCamera = player
            .GetNode<DynamicCamera3D>("DynamicCamera3D")
            .Camera ?? throw new InvalidOperationException("Third-person camera is missing.");
        Assert(thirdPersonCamera.Current, "First V press did not activate the shoulder camera.");
    }

    private void TestSwitchToIsometricCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent());
        TacticalCamera tacticalCamera = player.GetNode<TacticalCamera>("TacticalCamera3D");
        Assert(tacticalCamera.Current, "Second V press did not activate the isometric camera.");
    }

    private void TestCycleBackToFirstPerson()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent());
        Camera3D firstPersonCamera = player.GetNode<Camera3D>("CameraPivot/Camera3D");
        Assert(firstPersonCamera.Current, "Third V press did not restore the FPS camera.");
    }

    private void TestSwitchToTacticalCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent(Key.C));
        TacticalCamera tacticalCamera = player.GetNode<TacticalCamera>("TacticalCamera3D");
        Assert(tacticalCamera.Current, "C did not activate the tactical camera.");
    }

    private void TestSwitchBackFromTacticalCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent(Key.C));
        Camera3D firstPersonCamera = player.GetNode<Camera3D>("CameraPivot/Camera3D");
        Assert(firstPersonCamera.Current, "Second C press did not restore the FPS camera.");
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

    private static InputEventKey CreateToggleKeyEvent(Key keycode = Key.V)
    {
        return new InputEventKey
        {
            Keycode = keycode,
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
