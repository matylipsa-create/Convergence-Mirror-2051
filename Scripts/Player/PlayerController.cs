using System;
using System.IO;
using Godot;
using ConquerOfDarkness;
using Sinerys.Visuals;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Systems;
using Sinerys.Vision.Combat;
using Sinerys.Vision.Core;
using Sinerys.Vision.Progression;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class PlayerController : CharacterBody3D, IDamageReceiver, IGambitActionExecutor
{
    private const string GravitySetting = "physics/3d/default_gravity";

    private enum CameraMode
    {
        FirstPerson,
        Shoulder,
        Isometric
    }

    [Export(PropertyHint.Range, "0.1,30.0,0.1,or_greater")]
    public float MoveSpeed { get; set; } = 5.0f;

    [Export(PropertyHint.Range, "0.1,30.0,0.1,or_greater")]
    public float GroundAcceleration { get; set; } = 24.0f;

    [Export(PropertyHint.Range, "0.1,50.0,0.1,or_greater")]
    public float GroundDeceleration { get; set; } = 30.0f;

    [Export(PropertyHint.Range, "0.1,20.0,0.1,or_greater")]
    public float JumpVelocity { get; set; } = 4.5f;

    [Export(PropertyHint.Range, "0.1,1.0,0.05")]
    public float CrouchSpeedMultiplier { get; set; } = 0.5f;

    [Export(PropertyHint.Range, "0.7,1.5,0.05")]
    public float CrouchHeight { get; set; } = 1.0f;

    [Export(PropertyHint.Range, "1.0,2.5,0.05")]
    public float StandHeight { get; set; } = 1.8f;

    [Export(PropertyHint.Range, "0.5,2.5,0.05")]
    public float CrouchCameraHeight { get; set; } = 1.15f;

    [Export(PropertyHint.Range, "0.0,0.5,0.01")]
    public float CoyoteTimeSeconds { get; set; } = 0.1f;

    [Export(PropertyHint.Range, "0.0001,0.02,0.0001")]
    public float MouseSensitivity { get; set; } = 0.0025f;

    [Export(PropertyHint.Range, "30.0,89.0,1.0")]
    public float MaximumLookAngle { get; set; } = 85.0f;

    [Export(PropertyHint.Range, "1.0,10000.0,1.0")]
    public float MaxHealth { get; set; } = 100.0f;

    [Export]
    public StringName MoveLeftAction { get; set; } = "move_left";

    [Export]
    public StringName MoveRightAction { get; set; } = "move_right";

    [Export]
    public StringName MoveForwardAction { get; set; } = "move_forward";

    [Export]
    public StringName MoveBackAction { get; set; } = "move_back";

    [Export]
    public StringName JumpAction { get; set; } = "jump";

    [Export]
    public StringName CrouchAction { get; set; } = "crouch";

    [Export]
    public NodePath TacticalCameraPath { get; set; } = new("TacticalCamera3D");

    [Export]
    public StringName PopulationProfileId { get; set; } = "npc_opt_rattrap";

    private float _gravity;
    private SynerisAnchor? _synerisAnchor;
    private Camera3D? _camera;
    private Camera3D? _thirdPersonCamera;
    private DynamicCamera3D? _dynamicCamera;
    private TacticalCamera? _tacticalCamera;
    private MutagenMutationVisual? _mutationVisual;
    private Node3D? _cameraPivot;
    private CollisionShape3D? _collisionShape;
    private CapsuleShape3D? _capsuleShape;
    private float _standingCameraHeight;
    private WeaponController? _weapon;
    private DualWieldController? _dualWield;
    private float _baseWeaponDamage;
    private float _mutagenDamageMultiplier = 1.0f;
    private float _mutagenMoveSpeedMultiplier = 1.0f;
    private float _permanentDamageMultiplier = 1.0f;
    private float _permanentMoveSpeedMultiplier = 1.0f;
    private float _baseMaxHealth;
    private float _dnaMaxHealthMultiplier = 1.0f;
    private float _dnaMovementSpeedMultiplier = 1.0f;
    private int _appliedVitalityRank;
    private DnaProfile? _dnaProfile;
    private OperatorStats? _dnaStats;
    private float _dnaVisualJitter;
    private PopulationRenderingParams? _populationRendering;
    private float _mentalStability = 1.0f;
    private bool _isInsideBreach;
    private bool _isFractured;
    private InputBuffer? _inputBuffer;
    private Vector2 _previousInput;
    private float _health = 100.0f;
    private float _coyoteTimeRemaining;
    private bool _isDead;
    private bool _isCrouching;
    private CameraMode _cameraMode = CameraMode.FirstPerson;
    private static readonly StringName InputTag = new("player.movement");

    [Signal]
    public delegate void DamageTakenEventHandler(float amount, float health);

    [Signal]
    public delegate void DiedEventHandler();

    public float Health => _health;
    public bool IsDead => _isDead;
    public bool IsCrouching => _isCrouching;
    public OperatorStats? DnaStats => _dnaStats;
    public float CurrentMovementSpeed =>
        MoveSpeed * _mutagenMoveSpeedMultiplier * _permanentMoveSpeedMultiplier *
        _dnaMovementSpeedMultiplier *
        (_isCrouching ? CrouchSpeedMultiplier : 1.0f);

    internal Vector3 GetMovementDirection(Vector2 input) =>
        (GlobalBasis * new Vector3(input.X, 0.0f, input.Y)).Normalized();

    public float Heal(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Healing must be finite and non-negative.");
        if (_isDead || amount == 0.0f)
            return 0.0f;

        float previousHealth = _health;
        _health = Mathf.Min(Mathf.Max(1.0f, MaxHealth), _health + amount);
        return _health - previousHealth;
    }

    public override void _Ready()
    {
        _baseMaxHealth = MaxHealth;
        _health = Mathf.Max(1.0f, MaxHealth);
        AddToGroup("Player");
        _gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        _synerisAnchor = GetTree().GetFirstNodeInGroup("SynerisAnchor") as SynerisAnchor;
        _camera = GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
        _dynamicCamera = GetNodeOrNull<DynamicCamera3D>("DynamicCamera3D");
        _thirdPersonCamera = GetNodeOrNull<Camera3D>("DynamicCamera3D/SpringArm3D/Camera3D");
        _tacticalCamera = GetNodeOrNull<TacticalCamera>(TacticalCameraPath);
        _mutationVisual = GetNodeOrNull<MutagenMutationVisual>("MutagenMutationVisual");
        _cameraPivot = GetNodeOrNull<Node3D>("CameraPivot");
        _collisionShape = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        if (_collisionShape?.Shape is not CapsuleShape3D capsule)
            throw new InvalidOperationException(
                "PlayerController requires a CapsuleShape3D at CollisionShape3D.");

        _capsuleShape = (CapsuleShape3D)capsule.Duplicate();
        _collisionShape.Shape = _capsuleShape;
        StandHeight = Mathf.Max(StandHeight, _capsuleShape.Radius * 2.0f);
        CrouchHeight = Mathf.Clamp(CrouchHeight, _capsuleShape.Radius * 2.0f, StandHeight);
        _capsuleShape.Height = StandHeight;
        _collisionShape.Position = new Vector3(
            _collisionShape.Position.X,
            StandHeight * 0.5f,
            _collisionShape.Position.Z);
        _standingCameraHeight = _cameraPivot?.Position.Y ?? StandHeight * 0.9f;
        _weapon = _camera?.GetNodeOrNull<WeaponController>("WeaponController");
        _baseWeaponDamage = _weapon?.Damage ?? 0.0f;
        RefreshPermanentHordeUpgrades();
        if (_dnaProfile is null &&
            NpcPopulationCatalog.LoadDefault().TryGetProfile(
                PopulationProfileId.ToString(),
                out NpcPopulationProfile? profile) &&
            profile is not null)
        {
            ApplyPopulationProfile(profile);
        }
        RefreshDnaStats();
        _health = MaxHealth;
        _dualWield = GetNodeOrNull<DualWieldController>("DualWieldController");
        _inputBuffer = new InputBuffer();
        AddChild(_inputBuffer);
        Orchestrator eventBus = Orchestrator.Instance
            ?? throw new InvalidOperationException("Player requires the Orchestrator event bus.");
        eventBus.PermanentBossRewardPublished += OnPermanentBossRewardPublished;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public override void _ExitTree()
    {
        if (Orchestrator.Instance is { } eventBus && GodotObject.IsInstanceValid(eventBus))
            eventBus.PermanentBossRewardPublished -= OnPermanentBossRewardPublished;
    }

    public void SetMutagenDamageMultiplier(float multiplier)
    {
        if (!float.IsFinite(multiplier) || multiplier <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(multiplier));
        _mutagenDamageMultiplier = multiplier;
        UpdateWeaponDamage();
    }

    public void SetMutagenMoveSpeedMultiplier(float multiplier)
    {
        if (!float.IsFinite(multiplier) || multiplier <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(multiplier));
        _mutagenMoveSpeedMultiplier = multiplier;
    }

    public void ApplyDnaProfile(DnaProfile dnaProfile)
    {
        ArgumentNullException.ThrowIfNull(dnaProfile);
        dnaProfile.Validate();
        _populationRendering = null;
        _dnaVisualJitter = 0.0f;
        _dnaProfile = dnaProfile;
        RefreshDnaStats();
    }

    public void ApplyPopulationProfile(NpcPopulationProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (profile.DnaProfile is not { } dnaProfile)
            throw new InvalidDataException($"Population profile '{profile.Id}' has no DNA profile.");

        _mentalStability = profile.MentalState?.NormalizedStability ?? _mentalStability;
        _isFractured = profile.MentalState?.ThresholdMode == "IMAGINARY_NUMBER";
        _populationRendering = profile.RenderingParams;
        _dnaVisualJitter = _populationRendering?.WireframeJitterIntensity ?? 0.0f;
        _dnaProfile = dnaProfile;
        RefreshDnaStats();
    }

    public void SetMentalStability(float stability)
    {
        if (!float.IsFinite(stability) || stability is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(stability));
        _mentalStability = stability;
        RefreshDnaStats();
    }

    public void SetFractured(bool fractured)
    {
        _isFractured = fractured;
        RefreshDnaStats();
    }

    public void SetInsideBreach(bool insideBreach) => _isInsideBreach = insideBreach;

    public void ApplyQuantumDamage(float amount) =>
        ApplyDnaMitigatedDamage(amount, _dnaStats?.QuantumDamageResistance ?? 0.0f);

    public void ApplyBreachDamage(float amount) =>
        ApplyDnaMitigatedDamage(amount, _dnaStats?.BreachDamageResistance ?? 0.0f);

    public void ApplyBiologicalToxinDamage(float amount)
    {
        ValidateDnaDamageAmount(amount);
        if (_dnaStats?.IsBiologicalToxinImmune != true)
            ApplyDamage(amount);
    }

    public void ApplyRadiationPoisoningDamage(float amount, bool inTerrestrialRuins)
    {
        ValidateDnaDamageAmount(amount);
        if (inTerrestrialRuins &&
            _dnaStats?.IsRadiationPoisoningImmuneInTerrestrialRuins == true)
        {
            return;
        }

        ApplyDnaMitigatedDamage(amount, _dnaStats?.RadiationResistance ?? 0.0f);
    }

    public void RefreshPermanentHordeUpgrades()
    {
        GlobalManager global = GlobalManager.Instance;
        int vitalityRank = global.GetPermanentUpgradeRank("vitality");
        float previousMaxHealth = MaxHealth;
        MaxHealth = (_baseMaxHealth + vitalityRank * 10.0f) * _dnaMaxHealthMultiplier;
        if (vitalityRank > _appliedVitalityRank)
            _health = Mathf.Min(MaxHealth, _health + MaxHealth - previousMaxHealth);
        else
            _health = Mathf.Min(_health, MaxHealth);

        _appliedVitalityRank = vitalityRank;
        _permanentDamageMultiplier = global.GetPermanentDamageMultiplier();
        _permanentMoveSpeedMultiplier = global.GetPermanentMoveSpeedMultiplier();
        UpdateWeaponDamage();
    }

    private void OnPermanentBossRewardPublished(string payloadJson)
    {
        PermanentBossRewardPayload reward =
            GamePayloadJson.Deserialize<PermanentBossRewardPayload>(payloadJson);
        reward.Validate();
        if (!string.IsNullOrEmpty(reward.PassiveUpgradeId))
            RefreshPermanentHordeUpgrades();
    }

    private void UpdateWeaponDamage()
    {
        if (_weapon is not null)
            _weapon.Damage = _baseWeaponDamage * _mutagenDamageMultiplier * _permanentDamageMultiplier;
    }

    private void ApplyDnaMitigatedDamage(float amount, float resistance)
    {
        ValidateDnaDamageAmount(amount);
        ApplyDamage(amount * (1.0f - Mathf.Clamp(resistance, 0.0f, 1.0f)));
    }

    private static void ValidateDnaDamageAmount(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
    }

    private void RefreshDnaStats()
    {
        if (_dnaProfile is null || _baseMaxHealth <= 0.0f || MoveSpeed <= 0.0f)
            return;

        float previousMaximumHealth = MaxHealth;
        var stats = new OperatorStats
        {
            MaxHealth = _baseMaxHealth,
            MovementSpeed = MoveSpeed,
            VisualJitterFactor = _dnaVisualJitter,
            CurrentMentalStability = _mentalStability,
            IsFractured = _isFractured
        };
        DnaBiasEvaluator.ApplyBiases(stats, _dnaProfile);
        _dnaStats = stats;
        _dnaMaxHealthMultiplier = stats.MaxHealth / _baseMaxHealth;
        _dnaMovementSpeedMultiplier = stats.MovementSpeed / MoveSpeed;
        RefreshPermanentHordeUpgrades();
        if (previousMaximumHealth > 0.0f && _health > 0.0f)
            _health = Mathf.Min(MaxHealth, _health);
        UpdateDnaVisualInstability(stats.VisualInstabilityFactor);
    }

    private void UpdateDnaVisualInstability(float instability)
    {
        Color? emissionColor = _populationRendering?.GetEmissionColor();
        for (int index = 0; index < GetChildCount(); index++)
            UpdateDnaVisualInstabilityRecursive(GetChild(index), instability, emissionColor);
    }

    private static void UpdateDnaVisualInstabilityRecursive(
        Node node,
        float instability,
        Color? emissionColor)
    {
        switch (node)
        {
            case Sinerys.Vision.Visuals.PointLineSystem.PointCloudRenderer pointRenderer:
                if (emissionColor is { } pointColor)
                    pointRenderer.SetVisualParameters(instability, pointColor);
                else
                    pointRenderer.SetVisualInstabilityFactor(instability);
                break;
            case Sinerys.Vision.Visuals.PointLineSystem.LineChainRenderer lineRenderer:
                if (emissionColor is { } lineColor)
                    lineRenderer.SetVisualParameters(instability, lineColor);
                else
                    lineRenderer.SetVisualInstabilityFactor(instability);
                break;
        }

        for (int index = 0; index < node.GetChildCount(); index++)
            UpdateDnaVisualInstabilityRecursive(node.GetChild(index), instability, emissionColor);
    }

    public void ApplyDamage(float amount)
    {
        if (amount <= 0.0f || _isDead)
        {
            return;
        }

        _health = Mathf.Max(0.0f, _health - amount);
        EmitSignal(SignalName.DamageTaken, amount, _health);
        if (_health <= 0.0f)
        {
            _isDead = true;
            EmitSignal(SignalName.Died);
        }
    }

    public bool TryExecuteGambitAction(GambitAction action)
    {
        if (!CanExecuteGambitAction(action) || _isDead || _camera is null || _weapon is null)
        {
            return false;
        }

        Node3D? target = FindNearestEnemy();
        if (target is null)
            return false;

        Vector3 direction = target.GlobalPosition - _camera.GlobalPosition;
        if (direction.LengthSquared() <= 0.0001f)
            return false;

        _weapon.Fire(direction.Normalized());
        return true;
    }

    public bool CanExecuteGambitAction(GambitAction action) =>
        action is GambitAction.AttackNearbyEnemy or GambitAction.AttackSingleEnemy;

    public bool SetCrouching(bool crouching)
    {
        if (_capsuleShape is null || _collisionShape is null)
            throw new InvalidOperationException("Player crouch collision is not initialized.");

        if (crouching == _isCrouching)
            return true;

        if (!crouching && !CanStandUp())
            return false;

        _isCrouching = crouching;
        float height = crouching ? CrouchHeight : StandHeight;
        _capsuleShape.Height = height;
        _collisionShape.Position = new Vector3(
            _collisionShape.Position.X,
            height * 0.5f,
            _collisionShape.Position.Z);
        return true;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event.IsActionPressed(JumpAction))
            _inputBuffer?.RegisterPress(JumpAction.ToString());
        if (@event.IsActionPressed("fire"))
            _inputBuffer?.RegisterPress("fire");

        if (@event is InputEventKey tacticalToggle &&
            tacticalToggle.Pressed &&
            !tacticalToggle.Echo &&
            tacticalToggle.Keycode == Key.C)
        {
            SetCameraMode(_cameraMode == CameraMode.Isometric
                ? CameraMode.FirstPerson
                : CameraMode.Isometric);
            return;
        }

        if (@event is InputEventKey cameraToggle &&
            cameraToggle.Pressed &&
            !cameraToggle.Echo &&
            cameraToggle.Keycode == Key.V)
        {
            CameraMode nextMode = _cameraMode switch
            {
                CameraMode.FirstPerson => CameraMode.Shoulder,
                CameraMode.Shoulder => CameraMode.Isometric,
                _ => CameraMode.FirstPerson
            };
            SetCameraMode(nextMode);
            return;
        }

        if (@event is InputEventKey keyEvent &&
            keyEvent.Pressed &&
            keyEvent.Keycode == Key.Escape)
        {
            Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                ? Input.MouseModeEnum.Visible
                : Input.MouseModeEnum.Captured;
            return;
        }

        if (@event is not InputEventMouseMotion mouseMotion ||
            Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            return;
        }

        RotateY(-mouseMotion.Relative.X * MouseSensitivity);
        if (_cameraPivot is not null)
        {
            Vector3 pivotRotation = _cameraPivot.Rotation;
            float maxPitch = Mathf.DegToRad(MaximumLookAngle);
            pivotRotation.X = Mathf.Clamp(
                pivotRotation.X - mouseMotion.Relative.Y * MouseSensitivity,
                -maxPitch,
                maxPitch);
            _cameraPivot.Rotation = pivotRotation;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float deltaSeconds = (float)delta;
        SetCrouching(Input.IsActionPressed(CrouchAction));
        UpdateCrouchCamera(deltaSeconds);
        Vector3 velocity = Velocity;
        bool onFloor = IsOnFloor();

        if (onFloor)
        {
            _coyoteTimeRemaining = Mathf.Max(0.0f, CoyoteTimeSeconds);
        }
        else
        {
            velocity.Y -= _gravity * deltaSeconds;
            _coyoteTimeRemaining = Mathf.Max(0.0f, _coyoteTimeRemaining - deltaSeconds);
        }

        if (_inputBuffer?.WasPressedRecently(JumpAction.ToString()) == true &&
            (onFloor || _coyoteTimeRemaining > 0.0f))
        {
            velocity.Y = JumpVelocity;
            _coyoteTimeRemaining = 0.0f;
            _inputBuffer.Consume(JumpAction.ToString());
        }

        Vector2 input = Input.GetVector(
            MoveLeftAction,
            MoveRightAction,
            MoveForwardAction,
            MoveBackAction);

        if (_camera is not null &&
            _weapon is not null &&
            _inputBuffer?.ConsumeIfPressedRecently("fire") == true)
        {
            if (_dualWield is not null)
                _dualWield.FireWeapon(-_camera.GlobalBasis.Z);
            else
                _weapon.Fire(-_camera.GlobalBasis.Z);
        }

        if (input != _previousInput)
        {
            _previousInput = input;
            _synerisAnchor?.PublishInput(InputTag, input.Length(), new Vector3(input.X, 0.0f, input.Y));
        }

        Vector3 direction = GetMovementDirection(input);
        float acceleration = input == Vector2.Zero ? GroundDeceleration : GroundAcceleration;
        float movementSpeed = CurrentMovementSpeed;

        velocity.X = Mathf.MoveToward(
            velocity.X, direction.X * movementSpeed, acceleration * deltaSeconds);
        velocity.Z = Mathf.MoveToward(
            velocity.Z, direction.Z * movementSpeed, acceleration * deltaSeconds);

        Velocity = velocity;
        MoveAndSlide();
        if (!_isInsideBreach && _dnaStats is { PassiveRegenerationPerSecond: > 0.0f } dnaStats)
            Heal(dnaStats.PassiveRegenerationPerSecond * (float)delta);
        if (IsOnFloor())
            _coyoteTimeRemaining = Mathf.Max(0.0f, CoyoteTimeSeconds);
    }

    private void SetCameraMode(CameraMode mode)
    {
        Camera3D? camera = mode switch
        {
            CameraMode.FirstPerson => _camera,
            CameraMode.Shoulder => _thirdPersonCamera,
            CameraMode.Isometric => _tacticalCamera,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), "Unsupported camera mode.")
        };
        if (camera is null)
        {
            GD.PushError($"Player camera mode '{mode}' has no configured camera.");
            return;
        }

        camera.MakeCurrent();
        _cameraMode = mode;
        _mutationVisual?.SetThirdPersonVisible(mode != CameraMode.FirstPerson);
    }

    private Node3D? FindNearestEnemy()
    {
        Node3D? nearest = null;
        float nearestDistanceSquared = float.PositiveInfinity;
        foreach (Node node in GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is not Node3D candidate ||
                !GodotObject.IsInstanceValid(candidate))
            {
                continue;
            }

            float distanceSquared = GlobalPosition.DistanceSquaredTo(candidate.GlobalPosition);
            if (distanceSquared >= nearestDistanceSquared)
                continue;

            nearest = candidate;
            nearestDistanceSquared = distanceSquared;
        }

        return nearest;
    }

    private bool CanStandUp()
    {
        if (_capsuleShape is null || _collisionShape is null || GetWorld3D() is null)
            return false;

        var standShape = (CapsuleShape3D)_capsuleShape.Duplicate();
        standShape.Height = StandHeight;
        Transform3D standTransform = _collisionShape.GlobalTransform;
        standTransform.Origin += _collisionShape.GlobalBasis.Y *
            (StandHeight - _capsuleShape.Height) * 0.5f;

        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = standShape,
            Transform = standTransform,
            CollisionMask = CollisionMask,
            Exclude = new Godot.Collections.Array<Rid> { GetRid() },
            CollideWithAreas = false,
            CollideWithBodies = true
        };
        bool obstructed = GetWorld3D().DirectSpaceState.IntersectShape(query, 1).Count > 0;
        standShape.Dispose();
        return !obstructed;
    }

    private void UpdateCrouchCamera(float deltaSeconds)
    {
        if (_cameraPivot is null)
            return;

        Vector3 cameraPosition = _cameraPivot.Position;
        float targetHeight = _isCrouching ? CrouchCameraHeight : _standingCameraHeight;
        cameraPosition.Y = Mathf.MoveToward(cameraPosition.Y, targetHeight, 4.0f * deltaSeconds);
        _cameraPivot.Position = cameraPosition;

        float targetFov = _isCrouching ? 70.0f : 75.0f;
        if (_camera is not null)
            _camera.Fov = Mathf.MoveToward(_camera.Fov, targetFov, 20.0f * deltaSeconds);
        if (_thirdPersonCamera is not null)
            _thirdPersonCamera.Fov = Mathf.MoveToward(_thirdPersonCamera.Fov, targetFov, 20.0f * deltaSeconds);
    }
}
