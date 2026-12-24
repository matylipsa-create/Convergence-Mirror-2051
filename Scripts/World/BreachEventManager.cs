using System;
using System.Globalization;
using Godot;
using ConquerOfDarkness;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;

namespace Convergence.World;

public partial class BreachEventManager : Node
{
    private const string StatePath = "user://breach_event_state.txt";
    private const string BossId = "elite_colossus";

    [Export(PropertyHint.Range, "1,1440,1")]
    public float EventIntervalMinutes { get; set; } = 30.0f;

    [Export]
    public PackedScene? PlayerScene { get; set; }

    [Export]
    public PackedScene? BossScene { get; set; }

    private PlayerController? _player;
    private EliteColossus? _boss;
    private long _nextEventUnixSeconds;
    private int _defeatCount;
    private double _statusRefreshTimer;
    private float _playerRespawnTimer;

    [Signal]
    public delegate void StatusChangedEventHandler(string status);

    public string StatusText { get; private set; } = "BREACH // Initializing...";

    public override void _Ready()
    {
        if (!float.IsFinite(EventIntervalMinutes) || EventIntervalMinutes <= 0.0f)
            throw new InvalidOperationException("Breach event interval must be finite and positive.");
        if (PlayerScene is null || BossScene is null)
            throw new InvalidOperationException("Breach event manager requires player and boss scenes.");

        LoadState();
        SetStatus("BREACH // Event clock online.");
        RefreshStatus();
    }

    public override void _Process(double delta)
    {
        long now = checked((long)Time.GetUnixTimeFromSystem());
        if (_boss is not null && _player is null && _playerRespawnTimer > 0.0f)
        {
            _playerRespawnTimer -= (float)delta;
            if (_playerRespawnTimer <= 0.0f)
                SpawnPlayer();
        }

        if (_boss is null && now >= _nextEventUnixSeconds)
        {
            StartEvent();
            return;
        }

        _statusRefreshTimer += delta;
        if (_statusRefreshTimer < 1.0)
            return;

        _statusRefreshTimer = 0.0;
        RefreshStatus();
    }

    public override void _ExitTree()
    {
        if (_boss is not null && GodotObject.IsInstanceValid(_boss))
            _boss.Destroyed -= OnBossDefeated;
        if (_player is not null && GodotObject.IsInstanceValid(_player))
            _player.Died -= OnPlayerDied;
        if (_player is not null)
            Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void LoadState()
    {
        if (FileAccess.FileExists(StatePath))
        {
            using FileAccess file = FileAccess.Open(StatePath, FileAccess.ModeFlags.Read)
                ?? throw new InvalidOperationException(
                    $"Could not read breach event state: {FileAccess.GetOpenError()}.");
            string[] lines = file.GetAsText().Split(
                new[] { '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length != 2 ||
                !long.TryParse(lines[0], NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out _nextEventUnixSeconds) ||
                !int.TryParse(lines[1], NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out _defeatCount) ||
                _nextEventUnixSeconds <= 0 ||
                _defeatCount < 0)
            {
                throw new InvalidOperationException("Breach event state file is invalid.");
            }
            return;
        }

        _nextEventUnixSeconds = checked((long)Time.GetUnixTimeFromSystem() +
            (long)Math.Ceiling(EventIntervalMinutes * 60.0f));
        SaveState();
    }

    private void SaveState()
    {
        using FileAccess file = FileAccess.Open(StatePath, FileAccess.ModeFlags.Write)
            ?? throw new InvalidOperationException(
                $"Could not save breach event state: {FileAccess.GetOpenError()}.");
        file.StoreLine(_nextEventUnixSeconds.ToString(CultureInfo.InvariantCulture));
        file.StoreLine(_defeatCount.ToString(CultureInfo.InvariantCulture));
        file.Flush();
        if (file.GetError() != Error.Ok)
            throw new InvalidOperationException($"Could not save breach event state: {file.GetError()}.");
    }

    private void StartEvent()
    {
        if (_player is not null || _boss is not null)
            throw new InvalidOperationException("A breach encounter is already active.");

        AddChild(CreateCombatFloor());

        SpawnPlayer();

        _boss = (BossScene
            ?? throw new InvalidOperationException("Breach boss scene is unavailable."))
            .Instantiate<EliteColossus>();
        _boss.Name = "BreachColossus";
        _boss.Position = new Vector3(0.0f, 0.5f, -12.0f);
        _boss.Destroyed += OnBossDefeated;
        AddChild(_boss);

        GD.Print("[BreachEventManager] ¡Brecha activa en SS Alluvion! El Coloso ya es combatible.");
        SetStatus("BREACH LIVE // Coloso activo. Dispara y usa parry para vencerlo.");
    }

    private void SpawnPlayer()
    {
        _player = (PlayerScene
            ?? throw new InvalidOperationException("Breach player scene is unavailable."))
            .Instantiate<PlayerController>();
        _player.Name = "BreachEventPlayer";
        _player.Position = new Vector3(0.0f, 0.5f, 12.0f);
        _player.Died += OnPlayerDied;
        AddChild(_player);
        _playerRespawnTimer = 0.0f;
    }

    private static StaticBody3D CreateCombatFloor()
    {
        var floor = new StaticBody3D { Name = "BreachCombatFloor" };
        floor.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = new Vector3(80.0f, 1.0f, 80.0f) },
            Position = new Vector3(0.0f, -0.5f, 0.0f)
        });
        floor.AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new Vector2(80.0f, 80.0f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.07f, 0.09f, 0.13f),
                Roughness = 1.0f
            }
        });
        AddBreachPerimeterWalls(floor);
        return floor;
    }

    private static void AddBreachPerimeterWalls(StaticBody3D floor)
    {
        float halfSize = 40.0f;
        float wallCenterOffset = halfSize - 0.5f;
        AddBreachWall(floor, "BreachWallNorth", new Vector3(0.0f, 0.5f, wallCenterOffset),
            new Vector3(80.0f, 2.0f, 1.0f));
        AddBreachWall(floor, "BreachWallSouth", new Vector3(0.0f, 0.5f, -wallCenterOffset),
            new Vector3(80.0f, 2.0f, 1.0f));
        AddBreachWall(floor, "BreachWallEast", new Vector3(wallCenterOffset, 0.5f, 0.0f),
            new Vector3(1.0f, 2.0f, 80.0f));
        AddBreachWall(floor, "BreachWallWest", new Vector3(-wallCenterOffset, 0.5f, 0.0f),
            new Vector3(1.0f, 2.0f, 80.0f));
    }

    private static void AddBreachWall(StaticBody3D parent, string name, Vector3 position, Vector3 size)
    {
        var body = new StaticBody3D { Name = name, Position = position };
        body.AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = size }
        });
        body.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size }
        });
        parent.AddChild(body);
    }

    private void OnBossDefeated()
    {
        if (_boss is not null && GodotObject.IsInstanceValid(_boss))
            _boss.Destroyed -= OnBossDefeated;
        _boss = null;
        _defeatCount = checked(_defeatCount + 1);
        var reward = new PermanentBossRewardPayload
        {
            Mode = "hub_breach",
            BossId = "elite_colossus",
            RewardId = $"hub_breach_colossus_{_defeatCount}",
            DefeatCount = _defeatCount,
            PassiveUpgradeId = "field_training"
        };
        GlobalManager.Instance.RecordPermanentBossRewardJson(GamePayloadJson.Serialize(reward));
        _nextEventUnixSeconds = checked((long)Time.GetUnixTimeFromSystem() +
            (long)Math.Ceiling(EventIntervalMinutes * 60.0f));
        SaveState();
        CleanupPlayer();
        GD.Print($"[BreachEventManager] Coloso derrotado. Recompensa permanente #{_defeatCount} registrada.");
        RefreshStatus();
    }

    private void OnPlayerDied()
    {
        CleanupPlayer();
        _playerRespawnTimer = 5.0f;
        SetStatus("BREACH LIVE // Piloto caído; reinserción en 5 segundos.");
    }

    private void CleanupPlayer()
    {
        if (_player is not null && GodotObject.IsInstanceValid(_player))
        {
            _player.Died -= OnPlayerDied;
            _player.QueueFree();
        }
        _player = null;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void RefreshStatus()
    {
        if (_boss is not null && GodotObject.IsInstanceValid(_boss))
        {
            if (_player is null && _playerRespawnTimer > 0.0f)
            {
                SetStatus($"BREACH LIVE // Reinserción en {_playerRespawnTimer:0} segundos.");
                return;
            }

            SetStatus(
                $"BREACH LIVE // COLOSSUS  {_boss.CurrentHealth:0}/{_boss.MaxHealth:0} HP");
            return;
        }

        long secondsRemaining = Math.Max(
            0L,
            _nextEventUnixSeconds - checked((long)Time.GetUnixTimeFromSystem()));
        long minutes = secondsRemaining / 60;
        long seconds = secondsRemaining % 60;
        SetStatus($"BREACH // Próximo Coloso en {minutes:00}:{seconds:00}");
    }

    private void SetStatus(string status)
    {
        if (string.Equals(StatusText, status, StringComparison.Ordinal))
            return;

        StatusText = status;
        EmitSignal(SignalName.StatusChanged, status);
    }
}
