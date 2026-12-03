using System;
using ConquerOfDarkness.Core;
using Godot;
using Sinerys.Systems;
using Sinerys.Vision.Modes.Horde;
using Sinerys.Vision.Modes.PvPvE;
using Sinerys.Vision.World;

namespace ConquerOfDarkness.Tests;

public partial class GameModesIntegrationTestRunner : Node
{
    private int _failures;
    private int _tests;

    public override void _Ready()
    {
        Callable.From(RunTests).CallDeferred();
    }

    private async void RunTests()
    {
        const string savePath = "user://savegame_slot_1.json";
        bool hadSavedGame = Godot.FileAccess.FileExists(savePath);
        string savedGame = ReadUserFile(savePath, hadSavedGame);

        RunTest("Horde manager forwards wave events", TestHordeEvents);
        RunTest("PvPvE manager forwards team and match events", TestPvPvEEvents);
        RunTest("PvPvE fall eliminates the practice player", TestPvPvEFallElimination);
        RunTest("Terrain visual is radius-limited without changing collision", TestTerrainVisualRadius);
        RunTest("Tactical commands use shared gameplay actions", TestSharedGameplayActions);

        await ToSignal(GetTree().CreateTimer(0.75), SceneTreeTimer.SignalName.Timeout);
        RestoreUserFile(savePath, hadSavedGame, savedGame);
        GD.Print($"Game mode integration tests: {_tests - _failures}/{_tests} passed.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void TestHordeEvents()
    {
        Assert(HordeModeController.GetEnemyCountForWave(1) == 50 &&
               HordeModeController.GetEnemyCountForWave(5) == 50 &&
               HordeModeController.GetEnemyCountForWave(6) == 60 &&
               HordeModeController.GetEnemyCountForWave(10) == 60 &&
               HordeModeController.GetEnemyCountForWave(11) == 80 &&
               HordeModeController.GetEnemyCountForWave(15) == 80 &&
               HordeModeController.GetEnemyCountForWave(16) == 100 &&
               HordeModeController.GetEnemyCountForWave(19) == 100 &&
               HordeModeController.GetEnemyCountForWave(20) == 30 &&
               HordeModeController.GetEnemyCountForWave(21) == 104 &&
               HordeModeController.GetEnemyCountForWave(25) == 120,
            "Horde wave counts do not match the performance-conscious schedule.");

        bool hadSavedProgress = Godot.FileAccess.FileExists("user://horde_progress.json");
        string savedProgress = ReadUserFile("user://horde_progress.json", hadSavedProgress);
        EventBus eventBus = EventBus.Instance;
        int startedWave = 0;
        int progressWave = 0;
        int bossWave = 0;
        void OnWaveStarted(int wave, int _, int __) => startedWave = wave;
        void OnWaveProgress(int wave, int _, int __, int ___) => progressWave = wave;
        void OnBossSpawned(int wave, string _) => bossWave = wave;

        eventBus.OnHordeWaveStarted += OnWaveStarted;
        eventBus.OnHordeWaveProgress += OnWaveProgress;
        eventBus.OnHordeBossSpawned += OnBossSpawned;

        HordeModeController? horde = null;
        try
        {
            PackedScene scene = ResourceLoader.Load<PackedScene>(
                "res://Scenes/Modes/Horde/HordeCamp.tscn")
                ?? throw new InvalidOperationException("HordeCamp scene could not be loaded.");
            horde = scene.Instantiate<HordeModeController>();
            AddChild(horde);

            Assert(horde.TotalWaves == HordeModeController.VerticalSliceWaveCap,
                "Horde vertical slice must be capped at four waves.");
            horde.SetDynamicSpawnMultiplier(1.5f);
            horde.SetDynamicMaximumConcurrentEnemies(150);
            Assert(Mathf.IsEqualApprox(horde.DynamicSpawnMultiplier, 1.5f),
                "Horde manager did not apply the dynamic spawn multiplier.");
            Assert(horde.DynamicMaximumConcurrentEnemies == 150,
                "Horde manager did not apply the dynamic enemy limit.");

            Assert(horde.CurrentWave == 1, "Horde manager did not auto-start wave 1.");
            Assert(startedWave == 1, "Horde wave-start event was not forwarded.");
            Assert(progressWave == 1, "Horde wave-progress event was not forwarded.");
            int expectedWaveCount = Mathf.Min(
                HordeModeController.MaximumWaveEnemyQuota,
                Mathf.Min(
                    3000,
                    Mathf.CeilToInt(
                        HordeModeController.GetEnemyCountForWave(1) *
                        horde.CurrentBreachDirective.SpawnPressureMultiplier *
                        horde.DynamicSpawnMultiplier)));
            Assert(horde.CurrentWaveEnemyCount == expectedWaveCount,
                "Horde wave size did not reflect the dynamic spawn multiplier.");
            Assert(bossWave == 0, "A non-leader wave emitted a boss event.");

            horde.SetDynamicSpawnMultiplier(2.0f);
            int expectedUpdatedWaveCount = Mathf.Min(
                HordeModeController.MaximumWaveEnemyQuota,
                Mathf.Min(
                    3000,
                    Mathf.CeilToInt(
                        HordeModeController.GetEnemyCountForWave(1) *
                        horde.CurrentBreachDirective.SpawnPressureMultiplier *
                        horde.DynamicSpawnMultiplier)));
            Assert(horde.CurrentWaveEnemyCount == expectedUpdatedWaveCount,
                "Changing the dynamic multiplier did not update the active wave target.");

            horde.SetDynamicSpawnMultiplier(0.8f);
            Assert(Mathf.IsEqualApprox(horde.DynamicSpawnMultiplier, 0.8f),
                "FPS Guard could not lower the Horde spawn multiplier below one.");
        }
        finally
        {
            horde?.Free();
            RestoreUserFile("user://horde_progress.json", hadSavedProgress, savedProgress);
            eventBus.OnHordeWaveStarted -= OnWaveStarted;
            eventBus.OnHordeWaveProgress -= OnWaveProgress;
            eventBus.OnHordeBossSpawned -= OnBossSpawned;
        }
    }

    private void TestPvPvEEvents()
    {
        EventBus eventBus = EventBus.Instance;
        int assignedTeam = -1;
        int assignedSlot = -1;
        int eliminatedTeams = 0;
        int winningTeam = -1;
        void OnTeamAssigned(long _, int teamIndex, int slotIndex)
        {
            assignedTeam = teamIndex;
            assignedSlot = slotIndex;
        }
        void OnTeamEliminated(int _) => eliminatedTeams++;
        void OnMatchWon(int teamIndex) => winningTeam = teamIndex;

        eventBus.OnPvPvETeamAssigned += OnTeamAssigned;
        eventBus.OnPvPvETeamEliminated += OnTeamEliminated;
        eventBus.OnPvPvEMatchWon += OnMatchWon;

        PvPvEArenaController? arena = null;
        try
        {
            PackedScene scene = ResourceLoader.Load<PackedScene>(
                "res://Scenes/Modes/PvPvE/PvPvEArena.tscn")
                ?? throw new InvalidOperationException("PvPvE arena scene could not be loaded.");
            arena = scene.Instantiate<PvPvEArenaController>();
            arena.SpawnPracticeBot = false;
            AddChild(arena);

            Assert(assignedTeam == 0 && assignedSlot == 0,
                "PvPvE host assignment was not forwarded with the expected team and slot.");
            arena.EliminateTeam(0);
            arena.EliminateTeam(1);
            arena.EliminateTeam(2);
            Assert(eliminatedTeams == 3, "PvPvE team-elimination events were not forwarded.");
            Assert(winningTeam == 3, "PvPvE match-winner event was not forwarded.");
        }
        finally
        {
            arena?.Free();
            eventBus.OnPvPvETeamAssigned -= OnTeamAssigned;
            eventBus.OnPvPvETeamEliminated -= OnTeamEliminated;
            eventBus.OnPvPvEMatchWon -= OnMatchWon;
        }
    }

    private void TestSharedGameplayActions()
    {
        var inputManager = new InputManager();
        AddChild(inputManager);
        string? command = null;
        inputManager.TacticalCommandIssued += value => command = value;

        inputManager._Input(new InputEventAction { Action = "attack", Pressed = true });
        Assert(command == "Atacar", "Attack did not use the shared attack action.");
        inputManager._Input(new InputEventAction { Action = "parry", Pressed = true });
        Assert(command == "Defensa", "Defense did not use the shared parry action.");
        inputManager._Input(new InputEventAction { Action = "medkit", Pressed = true });
        Assert(command == "Curar", "Healing did not use the shared medkit action.");
        inputManager._Input(new InputEventAction { Action = "interact", Pressed = true });
        Assert(command == "Items", "Items did not use the shared interaction action.");

        Assert(HasLeftMouseBinding("fire") && HasLeftMouseBinding("attack"),
            "The firing and attack actions must share the left mouse button.");
        var physicalLeftClick = new InputEventMouseButton
        {
            ButtonIndex = MouseButton.Left,
            Pressed = true
        };
        Assert(InputMap.EventIsAction(physicalLeftClick, "fire"),
            "A physical left-click event does not resolve to the fire action.");
        Assert(InputMap.EventIsAction(physicalLeftClick, "attack"),
            "A physical left-click event does not resolve to the attack action.");
        inputManager.Free();
    }

    private void TestPvPvEFallElimination()
    {
        PvPvEArenaController arena = GD.Load<PackedScene>(
                "res://Scenes/Modes/PvPvE/PvPvEArena.tscn")
            .Instantiate<PvPvEArenaController>();
        arena.SpawnPracticeBot = true;

        try
        {
            AddChild(arena);
            PlayerController player = arena.GetNode<PlayerController>("Player");
            Assert(!player.IsDead, "The practice player was dead before falling.");
            arena._PhysicsProcess(0.0);
            Assert(arena.AliveTeamCount == PvPvEArenaController.TeamCount,
                "The practice player was eliminated while still inside the arena.");

            player.GlobalPosition = new Vector3(0.0f, -30.0f, 12.0f);
            arena._PhysicsProcess(0.0);
            Assert(player.IsDead && player.Health == 0.0f,
                "Falling below the PvPvE arena did not lethally damage the practice player.");
            Assert(arena.AliveTeamCount == PvPvEArenaController.TeamCount - 1,
                "The practice player's fall did not eliminate team 0.");
        }
        finally
        {
            arena.Free();
        }
    }

    private void TestTerrainVisualRadius()
    {
        var floorBody = new StaticBody3D { Name = "TerrainVisibilityTestFloor" };
        var floorSource = new MeshInstance3D
        {
            Name = "TerrainVisibilitySource",
            Mesh = new PlaneMesh { Size = new Vector2(50.0f, 50.0f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.2f, 0.3f, 0.4f),
                Roughness = 1.0f
            }
        };
        var floorCollision = new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(50.0f, 1.0f, 50.0f) }
        };
        Shape3D sourceCollisionShape = floorCollision.Shape
            ?? throw new InvalidOperationException("The source floor collision shape was not created.");
        floorBody.AddChild(floorSource);
        floorBody.AddChild(floorCollision);
        AddChild(floorBody);

        var player = new Node3D { Position = new Vector3(7.0f, 2.0f, -4.0f) };
        AddChild(player);
        var destructibleVisual = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = Vector3.One },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = Colors.Red }
        };
        AddChild(destructibleVisual);

        Mesh sourceMesh = floorSource.Mesh
            ?? throw new InvalidOperationException("The source terrain mesh was not created.");
        PlayerCenteredTerrainVisual visual =
            PlayerCenteredTerrainVisual.Attach(this, player, floorSource);
        visual._Process(0.0);

        Assert(floorSource.Visible, "The source terrain mesh was hidden.");
        Assert(ReferenceEquals(floorSource.Mesh, sourceMesh),
            "The terrain source geometry was replaced instead of clipped.");
        Assert(!floorCollision.Disabled &&
               ReferenceEquals(floorCollision.Shape, sourceCollisionShape),
            "Terrain visibility changed or removed the floor collision.");
        Assert(destructibleVisual.Visible, "A separate destructible visual was hidden.");
        Assert(Mathf.IsEqualApprox(visual.GlobalPosition.X, player.GlobalPosition.X) &&
               Mathf.IsEqualApprox(visual.GlobalPosition.Z, player.GlobalPosition.Z),
            "The clipped floor visual did not follow the player's horizontal center.");

        ShaderMaterial terrainMaterial = floorSource.MaterialOverride as ShaderMaterial
            ?? throw new InvalidOperationException("The terrain radius shader was not applied.");
        string shaderCode = terrainMaterial.Shader?.Code
            ?? throw new InvalidOperationException("The terrain radius shader has no code.");
        Assert(shaderCode.Contains("distance(terrain_world_xz, terrain_center)") &&
               shaderCode.Contains("discard"),
            "The terrain shader does not discard fragments outside the player-centered radius.");
        Assert(Mathf.IsEqualApprox(
                terrainMaterial.GetShaderParameter("maximum_visibility_radius").AsSingle(),
                PlayerCenteredTerrainVisual.MaximumVisibilityRadius),
            "The terrain shader uses an unexpected visibility radius.");
        Vector2 initialCenter =
            terrainMaterial.GetShaderParameter("terrain_center").AsVector2();
        Assert(Mathf.IsEqualApprox(initialCenter.X, player.GlobalPosition.X) &&
               Mathf.IsEqualApprox(initialCenter.Y, player.GlobalPosition.Z),
            "The terrain shader was not initialized at the player's horizontal center.");

        player.Position = new Vector3(12.0f, 2.0f, 9.0f);
        visual._Process(0.0);
        Vector2 updatedCenter =
            terrainMaterial.GetShaderParameter("terrain_center").AsVector2();
        Assert(Mathf.IsEqualApprox(updatedCenter.X, player.GlobalPosition.X) &&
               Mathf.IsEqualApprox(updatedCenter.Y, player.GlobalPosition.Z),
            "The terrain shader did not follow the player's horizontal movement.");

        visual.Free();
        player.Free();
        floorBody.Free();
        destructibleVisual.Free();
    }

    private static bool HasLeftMouseBinding(string action)
    {
        foreach (InputEvent inputEvent in InputMap.ActionGetEvents(action))
        {
            if (inputEvent is InputEventMouseButton { ButtonIndex: MouseButton.Left })
                return true;
        }

        return false;
    }

    private void RunTest(string name, Action test)
    {
        _tests++;
        try
        {
            test();
            GD.Print($"[PASS] {name}");
        }
        catch (Exception exception)
        {
            _failures++;
            GD.PushError($"[FAIL] {name}: {exception}");
        }
    }

    private static string ReadUserFile(string path, bool exists)
    {
        if (!exists)
        {
            return string.Empty;
        }

        using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read)
            ?? throw new InvalidOperationException($"Could not read {path}: {Godot.FileAccess.GetOpenError()}.");
        return file.GetAsText();
    }

    private static void RestoreUserFile(string path, bool existed, string originalContents)
    {
        if (existed)
        {
            using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write)
                ?? throw new InvalidOperationException(
                    $"Could not restore {path}: {Godot.FileAccess.GetOpenError()}.");
            file.StoreString(originalContents);
            return;
        }

        if (Godot.FileAccess.FileExists(path))
        {
            Error error = DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path));
            if (error != Error.Ok)
            {
                throw new InvalidOperationException($"Could not remove test-created {path}: {error}.");
            }
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
