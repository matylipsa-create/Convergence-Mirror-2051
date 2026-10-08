using Godot;
using System;
using Sinerys.Vision.Core.Pooling;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace Sinerys.Vision.Vehicles;

public partial class BonusStageController : Node3D
{
    private const int TargetCapacity = 16;
    private const int PickupCapacity = 12;
    private const int ProjectileCapacity = 24;
    private const float TargetSpawnInterval = 0.85f;
    private const float PickupSpawnInterval = 1.4f;
    private const float ArenaHalfWidth = 8.0f;
    private const float ArenaHalfHeight = 5.0f;
    private static readonly StringName MoveLeftAction = new("move_left");
    private static readonly StringName MoveRightAction = new("move_right");
    private static readonly StringName MoveForwardAction = new("move_forward");
    private static readonly StringName MoveBackAction = new("move_back");
    private static readonly StringName BoostAction = new("interact");
    private static readonly StringName DashAction = new("dodge");
    private static readonly StringName FireAction = new("fire");
    private static readonly StringName PolarityAction = new("cycle_mutagen");
    private static readonly string[] DigitGlyphs = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };
    private static readonly string[] MultiplierGlyphs = { "x1", "x2", "x3", "x4", "x5" };
    private static readonly string[] RouteGlyphs = { "1", "2", "3" };
    private static readonly string[] PolarityGlyphs = { "POLARITY JADE  [Q]", "POLARITY AZURE  [Q]" };

    [Export] public float ForwardSpeed { get; set; } = 20.0f;
    [Export] public float StrafeSpeed { get; set; } = 10.0f;
    [Export] public float BoostMultiplier { get; set; } = 1.8f;

    private readonly Node3D?[] _targets = new Node3D[TargetCapacity];
    private readonly Node3D?[] _pickups = new Node3D[PickupCapacity];
    private readonly int[] _pickupPolarities = new int[PickupCapacity];
    private readonly Node3D?[] _projectiles = new Node3D[ProjectileCapacity];
    private readonly RandomNumberGenerator _random = new();

    private VehicleManager _vehicleManager = null!;
    private VehicleChassisData _chassis = null!;
    private Node3D _vehicle = null!;
    private Label _multiplierLabel = null!;
    private Label _routeLabel = null!;
    private Label _polarityLabel = null!;
    private Label[] _scoreDigits = Array.Empty<Label>();
    private Label[] _scrapDigits = Array.Empty<Label>();
    private Label[] _shieldDigits = Array.Empty<Label>();
    private ObjectPool<Node3D> _targetPool = null!;
    private ObjectPool<Node3D> _pickupPool = null!;
    private ObjectPool<Node3D> _projectilePool = null!;
    private StandardMaterial3D _targetMaterial = null!;
    private StandardMaterial3D _pickupMaterials0 = null!;
    private StandardMaterial3D _pickupMaterials1 = null!;
    private StandardMaterial3D _projectileMaterial = null!;
    private ProgressBar _timeBar = null!;
    private float _effectiveSpeed;
    private float _effectiveFirepower;
    private float _effectiveArmor;
    private float _targetSpawnTimer;
    private float _pickupSpawnTimer;
    private float _fireTimer;
    private float _dashCooldown;
    private float _nextRouteNodeTime = 20.0f;
    private int _routeNode = 1;
    private int _shield;
    private int _polarity;

    public override void _Ready()
    {
        _vehicleManager = VehicleManager.Instance
            ?? throw new InvalidOperationException("Bonus stage requires the VehicleManager autoload.");
        _chassis = _vehicleManager.SelectedVehicle;
        if (!_vehicleManager.IsStageActive)
        {
            _vehicleManager.SetReturnToShelterAfterStage(false);
            _vehicleManager.StartVehicleStage(_vehicleManager.CurrentVehicle);
        }

        _random.Randomize();
        _shield = Mathf.Max(1, Mathf.RoundToInt(_vehicleManager.GetEffectiveStat("shield")));
        _effectiveSpeed = _vehicleManager.GetEffectiveStat("speed");
        _effectiveFirepower = _vehicleManager.GetEffectiveStat("firepower");
        _effectiveArmor = _vehicleManager.GetEffectiveStat("armor");
        CreateMaterials();
        CreateArena();
        CreateVehicle();
        CreatePools();
        CreateHud();
        _vehicleManager.VehicleScoreChanged += OnVehicleScoreChanged;
        UpdateHudValues();
    }

    public override void _ExitTree()
    {
        if (_vehicleManager is not null && GodotObject.IsInstanceValid(_vehicleManager))
            _vehicleManager.VehicleScoreChanged -= OnVehicleScoreChanged;

        if (_targetPool is null)
            return;

        ReleaseActiveActors(_targetPool, _targets);
        ReleaseActiveActors(_pickupPool, _pickups);
        ReleaseActiveActors(_projectilePool, _projectiles);
        _targetPool.ClearAvailable();
        _pickupPool.ClearAvailable();
        _projectilePool.ClearAvailable();
    }

    public override void _Process(double delta)
    {
        if (!_vehicleManager.IsStageActive)
            return;

        float elapsed = (float)delta;
        _fireTimer = Mathf.Max(0.0f, _fireTimer - elapsed);
        _dashCooldown = Mathf.Max(0.0f, _dashCooldown - elapsed);

        Vector2 movement = Input.GetVector(
            MoveLeftAction, MoveRightAction, MoveForwardAction, MoveBackAction);
        float vehicleSpeed = StrafeSpeed * Mathf.Max(0.5f, _effectiveSpeed / 80.0f);
        float boost = Input.IsActionPressed(BoostAction) ? BoostMultiplier : 1.0f;
        _vehicle.Position += new Vector3(
            movement.X * vehicleSpeed * boost * elapsed,
            -movement.Y * vehicleSpeed * boost * elapsed,
            0.0f);
        _vehicle.Position = new Vector3(
            Mathf.Clamp(_vehicle.Position.X, -ArenaHalfWidth, ArenaHalfWidth),
            Mathf.Clamp(_vehicle.Position.Y, -ArenaHalfHeight, ArenaHalfHeight),
            0.0f);

        if (Input.IsActionJustPressed(DashAction) && _dashCooldown <= 0.0f)
        {
            _vehicle.Position += new Vector3(movement.X, -movement.Y, 0.0f) * 2.0f;
            _dashCooldown = _chassis.Category == "interdimensional" ? 0.75f : 1.5f;
            _vehicle.Position = new Vector3(
                Mathf.Clamp(_vehicle.Position.X, -ArenaHalfWidth, ArenaHalfWidth),
                Mathf.Clamp(_vehicle.Position.Y, -ArenaHalfHeight, ArenaHalfHeight),
                0.0f);
        }

        if (_chassis.Category == "hover" && Input.IsActionJustPressed(PolarityAction))
        {
            _polarity = 1 - _polarity;
            _polarityLabel.Text = PolarityGlyphs[_polarity];
        }

        if (Input.IsActionPressed(FireAction) && _fireTimer <= 0.0f)
            FireProjectile();

        _targetSpawnTimer += elapsed;
        if (_targetSpawnTimer >= TargetSpawnInterval)
        {
            _targetSpawnTimer -= TargetSpawnInterval;
            SpawnTarget();
        }

        _pickupSpawnTimer += elapsed;
        if (_pickupSpawnTimer >= PickupSpawnInterval)
        {
            _pickupSpawnTimer -= PickupSpawnInterval;
            SpawnPickup();
        }

        UpdateTargets(elapsed);
        if (!_vehicleManager.IsStageActive)
            return;
        UpdatePickups(elapsed);
        UpdateProjectiles(elapsed);
        UpdateRouteProgress();
        _timeBar.Value = _vehicleManager.GetTimeRemaining();
    }

    private void CreateMaterials()
    {
        _targetMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.95f, 0.22f, 0.18f),
            EmissionEnabled = true,
            Emission = new Color(0.7f, 0.06f, 0.03f)
        };
        _pickupMaterials0 = CreateEmissiveMaterial(new Color(0.25f, 0.92f, 0.68f));
        _pickupMaterials1 = CreateEmissiveMaterial(new Color(0.3f, 0.62f, 1.0f));
        _projectileMaterial = CreateEmissiveMaterial(new Color(1.0f, 0.84f, 0.28f));
    }

    private void CreateArena()
    {
        var camera = new Camera3D
        {
            Position = new Vector3(0.0f, 6.0f, -17.0f),
            Current = true,
            Fov = 58.0f
        };
        AddChild(camera);
        camera.LookAt(new Vector3(0.0f, 0.0f, 9.0f));

        var light = new DirectionalLight3D
        {
            Rotation = new Vector3(-0.6f, 0.35f, 0.0f),
            LightEnergy = 1.2f
        };
        AddChild(light);

        var floor = new MeshInstance3D
        {
            Position = new Vector3(0.0f, -5.7f, 8.0f),
            Mesh = new BoxMesh { Size = new Vector3(20.0f, 0.15f, 42.0f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.035f, 0.065f, 0.08f),
                Roughness = 0.9f
            }
        };
        AddChild(floor);
    }

    private void CreateVehicle()
    {
        _vehicle = new Node3D { Name = "Vehicle", Position = Vector3.Zero };
        AddChild(_vehicle);
        var bodyMesh = new BoxMesh
        {
            Size = _chassis.Category switch
            {
                "land" => new Vector3(1.3f, 0.5f, 2.8f),
                "amphibious" => new Vector3(2.2f, 0.9f, 2.8f),
                "hover" => new Vector3(1.8f, 0.45f, 2.3f),
                "interdimensional" => new Vector3(1.2f, 0.8f, 3.2f),
                _ => new Vector3(1.6f, 0.7f, 2.8f)
            }
        };
        var vehicleMesh = new MeshInstance3D
        {
            Name = "Chassis",
            Mesh = bodyMesh,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = Color.FromHtml(_chassis.Customization.PrimaryColor),
                Metallic = 0.35f,
                Roughness = 0.42f,
                EmissionEnabled = true,
                Emission = Color.FromHtml(_chassis.Customization.PrimaryColor) * 0.18f
            }
        };
        _vehicle.AddChild(vehicleMesh);
        AddVehiclePointLineOutline(bodyMesh.Size);
        if (!string.IsNullOrWhiteSpace(_chassis.Customization.Decal))
        {
            var decal = new Label3D
            {
                Text = _chassis.Customization.Decal.Replace("decal_", string.Empty).ToUpperInvariant(),
                Position = new Vector3(0.0f, 0.37f, 0.0f),
                FontSize = 28,
                OutlineSize = 3,
                Modulate = new Color(0.94f, 0.97f, 0.88f)
            };
            _vehicle.AddChild(decal);
        }
    }

    private void CreatePools()
    {
        var targetMesh = new SphereMesh { Radius = 0.68f, Height = 1.36f };
        var pickupMesh = new SphereMesh { Radius = 0.38f, Height = 0.76f };
        var projectileMesh = new BoxMesh { Size = new Vector3(0.18f, 0.18f, 0.72f) };

        _targetPool = new ObjectPool<Node3D>(
            () => CreatePooledActor(targetMesh, _targetMaterial, new Vector3(1.0f, 1.0f, 1.0f)),
            actor => actor.Visible = true,
            actor => actor.Visible = false,
            TargetCapacity,
            TargetCapacity);
        _pickupPool = new ObjectPool<Node3D>(
            () => CreatePooledActor(pickupMesh, _pickupMaterials0, new Vector3(1.0f, 1.0f, 1.0f)),
            actor => actor.Visible = true,
            actor => actor.Visible = false,
            PickupCapacity,
            PickupCapacity);
        _projectilePool = new ObjectPool<Node3D>(
            () => CreatePooledActor(
                projectileMesh,
                _projectileMaterial,
                Vector3.One),
            actor => actor.Visible = true,
            actor => actor.Visible = false,
            ProjectileCapacity,
            ProjectileCapacity);
    }

    private Node3D CreatePooledActor(Mesh mesh, Material material, Vector3 scale)
    {
        var actor = new Node3D { Scale = scale };
        actor.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material });
        AddChild(actor);
        actor.Visible = false;
        return actor;
    }

    private void CreateHud()
    {
        var canvas = new CanvasLayer();
        AddChild(canvas);
        var panel = new PanelContainer
        {
            Position = new Vector2(18.0f, 18.0f),
            CustomMinimumSize = new Vector2(440.0f, 138.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        canvas.AddChild(panel);
        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 4);
        panel.AddChild(content);

        var title = CreateHudLabel($"ARCADE RUN  //  {_chassis.DisplayName.ToUpperInvariant()}");
        title.AddThemeColorOverride("font_color", new Color(0.36f, 0.95f, 0.79f));
        title.AddThemeFontSizeOverride("font_size", 17);
        content.AddChild(title);

        HBoxContainer scoreRow = CreateHudRow(content, "SCORE");
        _scoreDigits = AddDigitDisplay(scoreRow, 9);
        scoreRow.AddChild(CreateHudLabel("MULTIPLIER"));
        _multiplierLabel = CreateHudLabel(MultiplierGlyphs[0]);
        scoreRow.AddChild(_multiplierLabel);

        HBoxContainer salvageRow = CreateHudRow(content, "SCRAP");
        _scrapDigits = AddDigitDisplay(salvageRow, 6);
        salvageRow.AddChild(CreateHudLabel("SHIELD"));
        _shieldDigits = AddDigitDisplay(salvageRow, 4);

        HBoxContainer routeRow = CreateHudRow(content, "ROUTE NODE");
        _routeLabel = CreateHudLabel(RouteGlyphs[0]);
        routeRow.AddChild(_routeLabel);
        routeRow.AddChild(CreateHudLabel("/ 3"));
        _polarityLabel = CreateHudLabel(
            _chassis.Category == "hover"
                ? PolarityGlyphs[0]
                : "WASD move  •  Mouse fire  •  E boost  •  Shift dash");
        content.AddChild(_polarityLabel);

        _timeBar = new ProgressBar
        {
            Position = new Vector2(24.0f, 142.0f),
            CustomMinimumSize = new Vector2(340.0f, 16.0f),
            MinValue = 0.0,
            MaxValue = _vehicleManager.StageTimeLimit,
            Value = _vehicleManager.GetTimeRemaining(),
            ShowPercentage = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        canvas.AddChild(_timeBar);

        var back = new Button
        {
            Text = "RETURN TO SHELTER",
            Position = new Vector2(18.0f, 174.0f),
            CustomMinimumSize = new Vector2(190.0f, 38.0f)
        };
        back.Pressed += ReturnToShelter;
        canvas.AddChild(back);
    }

    private void SpawnTarget()
    {
        int slot = FindFreeSlot(_targets);
        if (slot < 0)
            return;

        Node3D target = _targetPool.Acquire();
        target.Position = new Vector3(
            _random.RandfRange(-ArenaHalfWidth, ArenaHalfWidth),
            _random.RandfRange(-ArenaHalfHeight, ArenaHalfHeight),
            22.0f);
        _targets[slot] = target;
    }

    private void SpawnPickup()
    {
        int slot = FindFreeSlot(_pickups);
        if (slot < 0)
            return;

        int polarity = _random.RandiRange(0, 1);
        Node3D pickup = _pickupPool.Acquire();
        pickup.Position = new Vector3(
            _random.RandfRange(-ArenaHalfWidth, ArenaHalfWidth),
            _random.RandfRange(-ArenaHalfHeight, ArenaHalfHeight),
            22.0f);
        pickup.GetChild<MeshInstance3D>(0).MaterialOverride =
            polarity == 0 ? _pickupMaterials0 : _pickupMaterials1;
        _pickups[slot] = pickup;
        _pickupPolarities[slot] = polarity;
    }

    private void FireProjectile()
    {
        int slot = FindFreeSlot(_projectiles);
        if (slot < 0)
            return;

        Node3D projectile = _projectilePool.Acquire();
        projectile.Position = _vehicle.Position + new Vector3(0.0f, 0.0f, 1.35f);
        _projectiles[slot] = projectile;
        _fireTimer = Mathf.Clamp(0.42f - _effectiveFirepower / 500.0f, 0.12f, 0.36f);
    }

    private void UpdateTargets(float delta)
    {
        float targetSpeed = 7.0f + _effectiveSpeed * 0.025f;
        for (int index = 0; index < _targets.Length; index++)
        {
            Node3D? target = _targets[index];
            if (target is null)
                continue;

            target.Position -= new Vector3(0.0f, 0.0f, targetSpeed * delta);
            if (target.Position.Z <= 1.1f)
            {
                if (Mathf.Abs(target.Position.X - _vehicle.Position.X) < 1.8f &&
                    Mathf.Abs(target.Position.Y - _vehicle.Position.Y) < 1.5f)
                {
                    ApplyVehicleHit();
                    if (!_vehicleManager.IsStageActive)
                    {
                        ReleaseActor(_targetPool, _targets, index);
                        return;
                    }
                }

                ReleaseActor(_targetPool, _targets, index);
            }
        }
    }

    private void UpdatePickups(float delta)
    {
        for (int index = 0; index < _pickups.Length; index++)
        {
            Node3D? pickup = _pickups[index];
            if (pickup is null)
                continue;

            pickup.Position -= new Vector3(0.0f, 0.0f, 8.5f * delta);
            if (pickup.Position.Z <= 1.6f)
            {
                if (Mathf.Abs(pickup.Position.X - _vehicle.Position.X) < 1.7f &&
                    Mathf.Abs(pickup.Position.Y - _vehicle.Position.Y) < 1.4f)
                {
                    int scrap = _chassis.Category == "hover" && _pickupPolarities[index] == _polarity ? 2 : 1;
                    _vehicleManager.AwardArcadeAction(100, scrap);
                }

                ReleaseActor(_pickupPool, _pickups, index);
            }
        }
    }

    private void UpdateProjectiles(float delta)
    {
        for (int projectileIndex = 0; projectileIndex < _projectiles.Length; projectileIndex++)
        {
            Node3D? projectile = _projectiles[projectileIndex];
            if (projectile is null)
                continue;

            projectile.Position += new Vector3(0.0f, 0.0f, ForwardSpeed * delta);
            if (projectile.Position.Z > 24.0f)
            {
                ReleaseActor(_projectilePool, _projectiles, projectileIndex);
                continue;
            }

            for (int targetIndex = 0; targetIndex < _targets.Length; targetIndex++)
            {
                Node3D? target = _targets[targetIndex];
                if (target is null ||
                    projectile.Position.DistanceSquaredTo(target.Position) > 1.0f)
                {
                    continue;
                }

                ReleaseActor(_targetPool, _targets, targetIndex);
                ReleaseActor(_projectilePool, _projectiles, projectileIndex);
                _vehicleManager.AwardArcadeAction(50, 0);
                break;
            }
        }
    }

    private void ApplyVehicleHit()
    {
        int damage = Mathf.Max(4, 12 - Mathf.RoundToInt(_effectiveArmor / 20.0f));
        if (_chassis.Category == "amphibious")
            damage = Mathf.Max(3, damage - 2);
        _shield = Mathf.Max(0, _shield - damage);
        SetDigits(_shieldDigits, _shield);
        _vehicleManager.RegisterVehicleHit();
        _multiplierLabel.Text = MultiplierGlyphs[0];
        if (_shield == 0)
            _vehicleManager.CompleteStage(false);
    }

    private void UpdateRouteProgress()
    {
        if (_vehicleManager.StageTimer < _nextRouteNodeTime)
            return;

        _routeNode++;
        _nextRouteNodeTime += 20.0f;
        _routeLabel.Text = RouteGlyphs[Math.Min(_routeNode - 1, RouteGlyphs.Length - 1)];
        _vehicleManager.AwardArcadeAction(150, 5);
    }

    private void UpdateHudValues()
    {
        SetDigits(_scoreDigits, _vehicleManager.VehicleScore);
        SetDigits(_scrapDigits, _vehicleManager.ScrapCollected);
        SetDigits(_shieldDigits, _shield);
        _multiplierLabel.Text = MultiplierGlyphs[_vehicleManager.ScoreMultiplier - 1];
    }

    private void OnVehicleScoreChanged(int score) => UpdateHudValues();

    private void ReturnToShelter()
    {
        _vehicleManager.SetReturnToShelterAfterStage(true);
        _vehicleManager.CompleteStage(false);
    }

    private static int FindFreeSlot(Node3D?[] actors)
    {
        for (int index = 0; index < actors.Length; index++)
        {
            if (actors[index] is null)
                return index;
        }

        return -1;
    }

    private static void ReleaseActor(
        ObjectPool<Node3D> pool,
        Node3D?[] actors,
        int index)
    {
        Node3D? actor = actors[index];
        if (actor is null)
            return;

        actors[index] = null;
        pool.Release(actor);
    }

    private static void ReleaseActiveActors(ObjectPool<Node3D> pool, Node3D?[] actors)
    {
        for (int index = 0; index < actors.Length; index++)
            ReleaseActor(pool, actors, index);
    }

    private static StandardMaterial3D CreateEmissiveMaterial(Color color) => new()
    {
        AlbedoColor = color,
        EmissionEnabled = true,
        Emission = color * 0.45f,
        Metallic = 0.2f
    };

    private void AddVehiclePointLineOutline(Vector3 size)
    {
        Vector3 half = size * 0.5f;
        PointInstanceData[] points =
        {
            new(new Vector3(-half.X, -half.Y, -half.Z), Colors.White, 0.11f),
            new(new Vector3(half.X, -half.Y, -half.Z), Colors.White, 0.11f),
            new(new Vector3(half.X, half.Y, -half.Z), Colors.White, 0.11f),
            new(new Vector3(-half.X, half.Y, -half.Z), Colors.White, 0.11f),
            new(new Vector3(-half.X, -half.Y, half.Z), Colors.White, 0.11f),
            new(new Vector3(half.X, -half.Y, half.Z), Colors.White, 0.11f),
            new(new Vector3(half.X, half.Y, half.Z), Colors.White, 0.11f),
            new(new Vector3(-half.X, half.Y, half.Z), Colors.White, 0.11f)
        };
        LineInstanceData[] lines =
        {
            new(0, 1, new Color(0.34f, 0.96f, 0.82f), 0.035f),
            new(1, 2, new Color(0.34f, 0.96f, 0.82f), 0.035f),
            new(2, 3, new Color(0.34f, 0.96f, 0.82f), 0.035f),
            new(3, 0, new Color(0.34f, 0.96f, 0.82f), 0.035f),
            new(4, 5, new Color(0.95f, 0.7f, 0.31f), 0.035f),
            new(5, 6, new Color(0.95f, 0.7f, 0.31f), 0.035f),
            new(6, 7, new Color(0.95f, 0.7f, 0.31f), 0.035f),
            new(7, 4, new Color(0.95f, 0.7f, 0.31f), 0.035f),
            new(0, 4, new Color(0.34f, 0.96f, 0.82f), 0.035f),
            new(1, 5, new Color(0.34f, 0.96f, 0.82f), 0.035f),
            new(2, 6, new Color(0.34f, 0.96f, 0.82f), 0.035f),
            new(3, 7, new Color(0.34f, 0.96f, 0.82f), 0.035f)
        };
        var pointRenderer = new PointCloudRenderer { Name = "ChassisPoints" };
        pointRenderer.SetPoints(points);
        var lineRenderer = new LineChainRenderer { Name = "ChassisLines" };
        lineRenderer.SetGeometry(points, lines);
        _vehicle.AddChild(pointRenderer);
        _vehicle.AddChild(lineRenderer);
    }

    private static HBoxContainer CreateHudRow(VBoxContainer parent, string heading)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 4);
        parent.AddChild(row);
        row.AddChild(CreateHudLabel(heading));
        return row;
    }

    private static Label[] AddDigitDisplay(HBoxContainer parent, int digitCount)
    {
        var digits = new Label[digitCount];
        for (int index = 0; index < digitCount; index++)
        {
            Label digit = CreateHudLabel(DigitGlyphs[0]);
            digit.CustomMinimumSize = new Vector2(10.0f, 0.0f);
            digit.HorizontalAlignment = HorizontalAlignment.Right;
            parent.AddChild(digit);
            digits[index] = digit;
        }

        return digits;
    }

    private static Label CreateHudLabel(string text)
    {
        var label = new Label
        {
            Text = text,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeColorOverride("font_color", new Color(0.84f, 0.94f, 0.92f));
        label.AddThemeFontSizeOverride("font_size", 15);
        return label;
    }

    private static void SetDigits(Label[] labels, int value)
    {
        int remaining = Mathf.Clamp(value, 0, 999_999_999);
        for (int index = labels.Length - 1; index >= 0; index--)
        {
            labels[index].Text = DigitGlyphs[remaining % 10];
            remaining /= 10;
        }
    }
}
