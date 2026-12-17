using System;
using Godot;
using Sinerys.Combat;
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
        RunTest("C switches from FPS to shoulder camera", TestSwitchToShoulderCamera);
        RunTest("C switches from shoulder to isometric camera", TestSwitchToIsometricCamera);
        RunTest("C cycles from isometric back to FPS", TestCycleBackToFirstPerson);
        RunTest("U activates the tactical camera", TestSwitchToTacticalCamera);
        RunTest("U switches back to the FPS camera", TestSwitchBackFromTacticalCamera);
        RunTest("A.E.G.I.S. fusion restores every selected player camera", TestAegisFusionCameraRoundTrip);
        RunTest("Rejected A.E.G.I.S. fusion leaves the player camera active", TestRejectedAegisFusionCamera);
        RunTest("A.E.G.I.S. defeat restores the player camera", TestAegisDefeatRestoresCamera);
        RunTest("A.E.G.I.S. removal while piloted restores the player camera", TestAegisRemovalRestoresCamera);
        RunTest("Pilot exit while fused clears the A.E.G.I.S. camera", TestPilotExitClearsAegisCamera);

        GD.Print($"Dynamic camera tests: {13 - _failures}/13 passed.");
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
        Assert(thirdPersonCamera.Current, "First C press did not activate the shoulder camera.");
    }

    private void TestSwitchToIsometricCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent());
        TacticalCamera tacticalCamera = player.GetNode<TacticalCamera>("TacticalCamera3D");
        Assert(tacticalCamera.Current, "Second C press did not activate the isometric camera.");
    }

    private void TestCycleBackToFirstPerson()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent());
        Camera3D firstPersonCamera = player.GetNode<Camera3D>("CameraPivot/Camera3D");
        Assert(firstPersonCamera.Current, "Third C press did not restore the FPS camera.");
    }

    private void TestSwitchToTacticalCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent(Key.U));
        TacticalCamera tacticalCamera = player.GetNode<TacticalCamera>("TacticalCamera3D");
        Assert(tacticalCamera.Current, "U did not activate the tactical camera.");
    }

    private void TestSwitchBackFromTacticalCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        player._UnhandledInput(CreateToggleKeyEvent(Key.U));
        Camera3D firstPersonCamera = player.GetNode<Camera3D>("CameraPivot/Camera3D");
        Assert(firstPersonCamera.Current, "Second U press did not restore the FPS camera.");
    }

    private void TestAegisFusionCameraRoundTrip()
    {
        PlayerController player = GetOrCreatePlayer();
        Camera3D[] playerCameras =
        {
            player.GetNode<Camera3D>("CameraPivot/Camera3D"),
            player.GetNode<DynamicCamera3D>("DynamicCamera3D").Camera
                ?? throw new InvalidOperationException("Third-person camera is missing."),
            player.GetNode<TacticalCamera>("TacticalCamera3D")
        };
        AegisController aegis = CreateAegis(player);
        Camera3D aegisCamera = aegis.GetNode<Camera3D>("AegisCamera");

        try
        {
            foreach (Camera3D playerCamera in playerCameras)
            {
                SelectPlayerCamera(player, playerCamera);
                Assert(aegis.TryFusePilot(player), "A.E.G.I.S. rejected an in-range assigned pilot.");
                Assert(aegisCamera.Current, "Fusion did not activate the A.E.G.I.S. camera.");
                Assert(
                    !playerCameras[0].Current &&
                    !playerCameras[1].Current &&
                    !playerCameras[2].Current,
                    "A player camera remained active during A.E.G.I.S. fusion.");

                Assert(aegis.TryUnfusePilot(), "A.E.G.I.S. did not release its pilot.");
                Assert(playerCamera.Current, "Unfusion did not restore the selected player camera.");
                Assert(!aegisCamera.Current, "Unfusion left the A.E.G.I.S. camera active.");
            }
        }
        finally
        {
            aegis.Free();
        }
    }

    private void TestRejectedAegisFusionCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        Camera3D selectedCamera = GetCurrentPlayerCamera(player);
        AegisController aegis = CreateAegis(player);
        Camera3D aegisCamera = aegis.GetNode<Camera3D>("AegisCamera");
        PlayerController foreignPilot = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn")
            .Instantiate<PlayerController>();
        AddChild(foreignPilot);
        selectedCamera.MakeCurrent();

        try
        {
            aegis.GlobalPosition = player.GlobalPosition + Vector3.Right * 10.0f;
            Assert(!aegis.TryFusePilot(player), "Out-of-range fusion was accepted.");
            Assert(selectedCamera.Current, "Rejected out-of-range fusion changed the player camera.");
            Assert(!aegisCamera.Current, "Rejected out-of-range fusion activated the A.E.G.I.S. camera.");

            aegis.GlobalPosition = player.GlobalPosition;
            Assert(!aegis.TryFusePilot(foreignPilot), "Fusion accepted a pilot other than the assigned pilot.");
            Assert(selectedCamera.Current, "Rejected foreign-pilot fusion changed the player camera.");
            Assert(!aegisCamera.Current, "Rejected foreign-pilot fusion activated the A.E.G.I.S. camera.");
        }
        finally
        {
            foreignPilot.Free();
            selectedCamera.MakeCurrent();
            aegis.Free();
        }
    }

    private void TestAegisDefeatRestoresCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        Camera3D selectedCamera = GetCurrentPlayerCamera(player);
        AegisController aegis = CreateAegis(player);
        Camera3D aegisCamera = aegis.GetNode<Camera3D>("AegisCamera");

        try
        {
            Assert(aegis.TryFusePilot(player), "A.E.G.I.S. rejected an in-range assigned pilot.");
            aegis.ApplyDamage(aegis.MaxHp * 1000.0f);

            Assert(aegis.IsDefeated && aegis.IsRampage, "A.E.G.I.S. did not enter its defeat/rampage state.");
            Assert(!aegis.IsPiloted, "A.E.G.I.S. remained piloted after defeat.");
            Assert(selectedCamera.Current, "Defeat/rampage did not restore the selected player camera.");
            Assert(!aegisCamera.Current, "Defeat/rampage left the A.E.G.I.S. camera active.");
        }
        finally
        {
            aegis.Free();
        }
    }

    private void TestAegisRemovalRestoresCamera()
    {
        PlayerController player = GetOrCreatePlayer();
        Camera3D selectedCamera = GetCurrentPlayerCamera(player);
        AegisController aegis = CreateAegis(player);
        Camera3D aegisCamera = aegis.GetNode<Camera3D>("AegisCamera");

        try
        {
            Assert(aegis.TryFusePilot(player), "A.E.G.I.S. rejected an in-range assigned pilot.");
            RemoveChild(aegis);

            Assert(!aegis.IsPiloted, "Removing A.E.G.I.S. did not release its pilot.");
            Assert(selectedCamera.Current, "Removing A.E.G.I.S. did not restore the player camera.");
            Assert(!aegisCamera.Current, "Removing A.E.G.I.S. left its camera active.");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(aegis))
                aegis.Free();
        }
    }

    private void TestPilotExitClearsAegisCamera()
    {
        PlayerController player = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn")
            .Instantiate<PlayerController>();
        AddChild(player);
        AegisController aegis = CreateAegis(player);
        Camera3D aegisCamera = aegis.GetNode<Camera3D>("AegisCamera");

        try
        {
            Assert(aegis.TryFusePilot(player), "A.E.G.I.S. rejected an in-range assigned pilot.");
            RemoveChild(player);

            Assert(!aegis.IsPiloted, "Pilot _ExitTree did not release A.E.G.I.S.");
            Assert(!aegisCamera.Current, "Pilot _ExitTree left the A.E.G.I.S. camera active.");
        }
        finally
        {
            if (GodotObject.IsInstanceValid(player))
                player.Free();
            if (GodotObject.IsInstanceValid(aegis))
                aegis.Free();
            GetCurrentPlayerCamera(GetOrCreatePlayer()).MakeCurrent();
        }
    }

    private AegisController CreateAegis(PlayerController pilot)
    {
        AegisController aegis = GD.Load<PackedScene>("res://Scenes/Entities/Aegis.tscn")
            .Instantiate<AegisController>();
        AddChild(aegis);
        aegis.GlobalPosition = pilot.GlobalPosition;
        aegis.SetPilot(pilot);
        return aegis;
    }

    private static Camera3D GetCurrentPlayerCamera(PlayerController player)
    {
        Camera3D[] cameras =
        {
            player.GetNode<Camera3D>("CameraPivot/Camera3D"),
            player.GetNode<DynamicCamera3D>("DynamicCamera3D").Camera
                ?? throw new InvalidOperationException("Third-person camera is missing."),
            player.GetNode<TacticalCamera>("TacticalCamera3D")
        };
        foreach (Camera3D camera in cameras)
        {
            if (camera.Current)
                return camera;
        }

        throw new InvalidOperationException("The player has no active camera.");
    }

    private static void SelectPlayerCamera(PlayerController player, Camera3D camera)
    {
        for (int attempt = 0; attempt < 3 && !camera.Current; attempt++)
            player._UnhandledInput(CreateToggleKeyEvent());

        Assert(camera.Current, "C did not select the requested player camera.");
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

    private static InputEventKey CreateToggleKeyEvent(Key keycode = Key.C)
    {
        return new InputEventKey
        {
            Keycode = keycode,
            PhysicalKeycode = keycode,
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
