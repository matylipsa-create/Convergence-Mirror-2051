using System;
using Godot;
using ConquerOfDarkness;
using ConquerOfDarkness.Data;
using ConquerOfDarkness.Equipment;
using Convergence.Player;
using Sinerys.Core.Persistence;

namespace Sinerys.Combat;

[GlobalClass]
public partial class AegisController : CharacterBody3D, IDamageReceiver, IGambitActionExecutor
{
    private const string GravitySetting = "physics/3d/default_gravity";
    private const float RampageDurationSeconds = 10.0f;
    private const float EnemyRefreshIntervalSeconds = 0.25f;
    private const float PilotFusionRange = 4.5f;
    private const float DefaultWeaponDamage = 35.0f;

    [Signal]
    public delegate void HpDepletedEventHandler();

    [Signal]
    public delegate void RampageStartedEventHandler();

    [Signal]
    public delegate void RampageEndedEventHandler();

    [Signal]
    public delegate void PilotEjectedEventHandler();

    [Signal]
    public delegate void PilotFusionChangedEventHandler(bool isPiloted);

    [Export(PropertyHint.Range, "1,2000,1")]
    public float MaxHp { get; private set; } = 500.0f;

    [Export(PropertyHint.Range, "0,2000,1")]
    public float CurrentHp { get; private set; } = 500.0f;

    [Export(PropertyHint.Range, "0,1000,1")]
    public float Energy { get; private set; } = 100.0f;

    [Export(PropertyHint.Range, "0.1,50,0.1")]
    public float Speed { get; private set; } = 8.0f;

    [Export(PropertyHint.Range, "0.1,50,0.1")]
    public float RampageSpeed { get; private set; } = 18.0f;

    [Export]
    public PackedScene? PilotScene { get; set; }

    [Export]
    public NodePath VisualPath { get; set; } = new("VisualRoot/Body");

    [Export]
    public NodePath CameraPath { get; set; } = new("AegisCamera");

    private MeshInstance3D _bodyMesh = null!;
    private ShaderMaterial _rampageMaterial = null!;
    private Node3D _visualRoot = null!;
    private Camera3D _camera = null!;
    private GambitSystem _gambitSystem = null!;
    private AegisCoreSystem _coreSystem = null!;
    private PlayerController? _pilot;
    private Convergence.Binders.MechaWeaponHolsterBinder? _weaponHolsterBinder;
    private Node3D? _nearestEnemy;
    private Node3D? _nearestEnemyToPilot;
    private AegisLoadoutStats _loadoutStats;
    private GambitAction _currentGambit = GambitAction.AegisHoldPosition;
    private float _gravity;
    private float _rampageTimeRemaining;
    private float _enemyRefreshRemaining;
    private float _gambitRefreshRemaining;
    private float _weaponCooldownRemaining;
    private float _baseSpeed;
    private float _baseRampageSpeed;
    private Vector3 _baseVisualScale;
    private float _syncDamageMultiplier = 1.0f;
    private float _syncArmorMultiplier = 1.0f;
    private int _currentSyncSlotIndex = -1;
    private bool _isRampage;
    private bool _isDefeated;
    private bool _isPiloted;
    private bool _isWeaponEquipped;
    private bool _pendingPilotedWeaponFire;
    private Node3D? _pilotedWeaponTargetRoot;
    private bool _holsterEventsSubscribed;

    public bool IsRampage => _isRampage;
    public bool IsRampageActive => _isRampage;
    public bool IsDefeated => _isDefeated;
    public bool IsPiloted => _isPiloted;
    public int CurrentSyncSlotIndex => _currentSyncSlotIndex;
    public string CurrentSyncSlotName =>
        _currentSyncSlotIndex >= 0
            ? AegisSyncSlotCatalog.GetSlot(_currentSyncSlotIndex).Label
            : string.Empty;
    internal Camera3D FeedbackCamera => _camera;
    public FormState CurrentPilotPresetState =>
        _pilot is not null && GodotObject.IsInstanceValid(_pilot)
            ? _pilot.CurrentSymbiosisState
            : FormState.PilotHuman;
    public string CurrentPilotPresetName =>
        _pilot is not null && GodotObject.IsInstanceValid(_pilot)
            ? _pilot.CurrentAegisPresetName
            : "Piloto";
    internal bool IsWeaponEquipped => _isWeaponEquipped;
    internal bool HasPendingPilotedWeaponFire => _pendingPilotedWeaponFire;
    internal float WeaponCooldownRemaining => _weaponCooldownRemaining;
    public GambitAction CurrentCoreGambit => _currentGambit;
    public float TotalMassKg => _loadoutStats.TotalMassKg;
    public float WeaponDamage =>
        DefaultWeaponDamage * _loadoutStats.WeaponDamageMultiplier * _syncDamageMultiplier;
    public float ArmorRating => _loadoutStats.ArmorRating * _syncArmorMultiplier;

    public override void _Ready()
    {
        ValidateConfiguration();
        CurrentHp = Mathf.Clamp(CurrentHp, 0.0f, MaxHp);
        _gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        _bodyMesh = GetNodeOrNull<MeshInstance3D>(VisualPath)
            ?? throw new InvalidOperationException(
                $"{nameof(AegisController)} requires a MeshInstance3D at '{VisualPath}'.");
        _rampageMaterial = _bodyMesh.MaterialOverride as ShaderMaterial
            ?? throw new InvalidOperationException(
                $"{nameof(AegisController)} requires a ShaderMaterial on '{VisualPath}'.");
        _visualRoot = GetNodeOrNull<Node3D>("VisualRoot")
            ?? throw new InvalidOperationException(
                $"{nameof(AegisController)} requires a Node3D at 'VisualRoot'.");
        _baseVisualScale = _visualRoot.Scale;
        _camera = GetNodeOrNull<Camera3D>(CameraPath)
            ?? throw new InvalidOperationException(
                $"{nameof(AegisController)} requires a Camera3D at '{CameraPath}'.");

        PlayerProgressStore progressStore = GetNodeOrNull<PlayerProgressStore>("/root/PlayerProgressStore")
            ?? throw new InvalidOperationException("A.E.G.I.S. requires the PlayerProgressStore autoload.");
        PlayerProgressData progress = progressStore.CurrentProgress;
        progress.Validate();
        _coreSystem = GetNodeOrNull<AegisCoreSystem>("CoreSystem")
            ?? throw new InvalidOperationException("A.E.G.I.S. requires its CoreSystem child node.");
        _coreSystem.LoadProgress(progress);

        float healthRatio = MaxHp > 0.0f ? Mathf.Clamp(CurrentHp / MaxHp, 0.0f, 1.0f) : 1.0f;
        _loadoutStats = AegisCustomizationManager.CalculateLoadoutStats(
            progress.EquippedAegisPieces,
            progress.AegisArchetype);
        CoreProfileDefinition coreProfile = _coreSystem.CurrentProfile;
        MaxHp *= coreProfile.DefenseMultiplier * _loadoutStats.DurabilityMultiplier;
        CurrentHp = MaxHp * healthRatio;
        Speed *= coreProfile.MobilityMultiplier * _loadoutStats.MobilityMultiplier;
        RampageSpeed *= coreProfile.MobilityMultiplier * _loadoutStats.MobilityMultiplier;
        _baseSpeed = Speed;
        _baseRampageSpeed = RampageSpeed;
        ApplySyncSlot(AegisSyncSlotCatalog.GetSlot(0));

        _gambitSystem = new GambitSystem { Name = "CoreGambitSystem" };
        AddChild(_gambitSystem);
        _weaponHolsterBinder =
            GetNodeOrNull<Convergence.Binders.MechaWeaponHolsterBinder>("MechaWeaponHolster");
        if (_weaponHolsterBinder is not null && !_holsterEventsSubscribed)
        {
            _weaponHolsterBinder.StateChanged += OnHolsterStateChanged;
            _holsterEventsSubscribed = true;
            OnHolsterStateChanged((int)_weaponHolsterBinder.CurrentState);
        }
        AddToGroup("Aegis");
    }

    public override void _ExitTree()
    {
        if (_weaponHolsterBinder is not null && _holsterEventsSubscribed)
        {
            _weaponHolsterBinder.StateChanged -= OnHolsterStateChanged;
        }
        _holsterEventsSubscribed = false;
        _weaponHolsterBinder = null;

        if (_pilot is not null && GodotObject.IsInstanceValid(_pilot))
        {
            PlayerController pilot = _pilot;
            if (_isPiloted)
                TryUnfusePilot();
            pilot.OnAegisRemoved(this);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_isPiloted || @event is not InputEventMouseMotion mouseMotion ||
            Input.MouseMode != Input.MouseModeEnum.Captured)
        {
            return;
        }

        float sensitivity = 0.0025f;
        UserSettingsManager? settings =
            GetTree().Root.GetNodeOrNull<UserSettingsManager>("UserSettingsManager");
        if (settings is not null)
            sensitivity *= settings.Sensitivity;

        RotateY(-mouseMotion.Relative.X * sensitivity);
        Vector3 cameraRotation = _camera.Rotation;
        float invertY = settings?.InvertY == true ? -1.0f : 1.0f;
        cameraRotation.X = Mathf.Clamp(
            cameraRotation.X - mouseMotion.Relative.Y * sensitivity * invertY,
            Mathf.DegToRad(-70.0f),
            Mathf.DegToRad(70.0f));
        _camera.Rotation = cameraRotation;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = Mathf.Max(0.0f, (float)delta);
        _weaponCooldownRemaining = Mathf.Max(0.0f, _weaponCooldownRemaining - dt);
        Vector3 currentVelocity = Velocity;
        if (!IsOnFloor())
            currentVelocity.Y -= _gravity * dt;
        else if (currentVelocity.Y < 0.0f)
            currentVelocity.Y = 0.0f;

        Vector3 direction;
        if (_isRampage)
        {
            RefreshNearestEnemies(dt);
            direction = GetDirectionTo(_nearestEnemy);
            if (_nearestEnemy is not null && direction.LengthSquared() > 0.0f)
                FireAtEnemyWhenReady(_nearestEnemy);
        }
        else if (_isPiloted)
        {
            direction = GetPilotMovementDirection();
            if (Input.IsActionJustPressed("jump") && IsOnFloor())
                currentVelocity.Y = 4.5f;

            if (_isWeaponEquipped &&
                _pendingPilotedWeaponFire &&
                _weaponCooldownRemaining <= 0.0f)
            {
                _pendingPilotedWeaponFire = false;
                FirePilotedWeapon();
            }
        }
        else if (_pilot is not null && GodotObject.IsInstanceValid(_pilot))
        {
            UpdateAutonomousGambit(dt);
            direction = GetAutonomousMovementDirection();
        }
        else
        {
            direction = Vector3.Zero;
        }

        float moveSpeed = _isRampage ? RampageSpeed : Speed;
        currentVelocity.X = direction.X * moveSpeed;
        currentVelocity.Z = direction.Z * moveSpeed;
        Velocity = currentVelocity;
        MoveAndSlide();

        if (_isRampage)
        {
            _rampageTimeRemaining -= dt;
            if (_rampageTimeRemaining <= 0.0f)
                EjectPilot();
        }
    }

    public void SetPilot(PlayerController pilot)
    {
        ArgumentNullException.ThrowIfNull(pilot);
        if (!GodotObject.IsInstanceValid(pilot) || !pilot.IsInsideTree())
            throw new ArgumentException("Pilot must be a live node in the scene tree.", nameof(pilot));
        if (_pilot is not null && GodotObject.IsInstanceValid(_pilot) && _pilot != pilot)
            throw new InvalidOperationException("A.E.G.I.S. is already assigned to a different pilot.");

        _pilot = pilot;
        _enemyRefreshRemaining = 0.0f;
        _gambitRefreshRemaining = 0.0f;
    }

    public bool TryFusePilot(PlayerController pilot)
    {
        if (_isPiloted)
            return false;
        if (_isRampage || _isDefeated ||
            (_pilot is not null && GodotObject.IsInstanceValid(_pilot) && _pilot != pilot) ||
            !GodotObject.IsInstanceValid(pilot) ||
            !pilot.IsInsideTree() || GlobalPosition.DistanceTo(pilot.GlobalPosition) > PilotFusionRange)
        {
            return false;
        }

        SetPilot(pilot);
        _isPiloted = true;
        _currentGambit = GambitAction.AegisHoldPosition;
        pilot.EnterAegisFusion(this);
        _camera.MakeCurrent();
        EmitSignal(SignalName.PilotFusionChanged, true);
        return true;
    }

    public bool TryUnfusePilot()
    {
        if (!_isPiloted)
            return false;

        _isPiloted = false;
        if (_pilot is not null && GodotObject.IsInstanceValid(_pilot))
            _pilot.ExitAegisFusion(this, GlobalPosition, GlobalBasis);
        if (GodotObject.IsInstanceValid(_camera))
            _camera.Current = false;
        _enemyRefreshRemaining = 0.0f;
        _gambitRefreshRemaining = 0.0f;
        EmitSignal(SignalName.PilotFusionChanged, false);
        return true;
    }

    public bool TryCyclePilotPreset()
    {
        if (!_isPiloted || _pilot is null || !GodotObject.IsInstanceValid(_pilot))
            return false;

        return _pilot.CycleFusedAegisPreset(this);
    }

    internal void RequestPilotedWeaponFire(Node3D targetRoot)
    {
        if (!_isPiloted || _isRampage || _isDefeated)
            return;

        ArgumentNullException.ThrowIfNull(targetRoot);
        if (!GodotObject.IsInstanceValid(targetRoot) || !targetRoot.IsInsideTree())
            return;

        if (_isWeaponEquipped ||
            _weaponHolsterBinder?.CurrentState ==
                Convergence.Binders.MechaWeaponHolsterState.Deploying)
        {
            _pilotedWeaponTargetRoot = targetRoot;
            _pendingPilotedWeaponFire = true;
        }
    }

    public void DetachPilot(PlayerController pilot)
    {
        if (_pilot != pilot)
            return;

        if (_isPiloted)
            TryUnfusePilot();
        _pendingPilotedWeaponFire = false;
        _pilotedWeaponTargetRoot = null;
        _pilot = null;
    }

    public void CommandRegroup()
    {
        if (_isPiloted || _isRampage || _pilot is null || !GodotObject.IsInstanceValid(_pilot))
            return;

        _currentGambit = GambitAction.AegisRegroup;
        _gambitRefreshRemaining = 0.0f;
    }

    public bool CanExecuteGambitAction(GambitAction action) =>
        !_isPiloted &&
        !_isRampage &&
        _pilot is not null &&
        GodotObject.IsInstanceValid(_pilot) &&
        action is GambitAction.AegisRegroup or
            GambitAction.AegisDefendPilot or
            GambitAction.AegisEngageThreat or
            GambitAction.AegisFollowPilot or
            GambitAction.AegisHoldPosition;

    public bool TryExecuteGambitAction(GambitAction action)
    {
        if (!CanExecuteGambitAction(action))
            return false;

        _currentGambit = action;
        return true;
    }

    public void ApplyDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
        if (_isRampage || _isDefeated || amount == 0.0f)
            return;

        float effectiveDamage = amount * 100.0f / (100.0f + ArmorRating);
        CurrentHp = Mathf.Max(0.0f, CurrentHp - effectiveDamage);
        if (CurrentHp <= 0.0f)
        {
            _isDefeated = true;
            EmitSignal(SignalName.HpDepleted);
            TriggerRampageProtocol();
        }
    }

    public void ApplySyncSlot(in AegisSyncSlotDefinition slot)
    {
        if (_isRampage || _isDefeated)
            throw new InvalidOperationException("A.E.G.I.S. sync slots cannot change during rampage or defeat.");
        if ((uint)slot.Index >= 3)
            throw new ArgumentOutOfRangeException(nameof(slot));

        _currentSyncSlotIndex = slot.Index;
        _syncDamageMultiplier = slot.DamageMultiplier;
        _syncArmorMultiplier = slot.ArmorMultiplier;
        Speed = _baseSpeed * slot.MobilityMultiplier;
        RampageSpeed = _baseRampageSpeed * slot.MobilityMultiplier;
        _visualRoot.Scale = _baseVisualScale * slot.CompanionVisualScale;
        _rampageMaterial.SetShaderParameter("rampage_primary", slot.PalettePrimary);
        _rampageMaterial.SetShaderParameter("rampage_secondary", slot.PaletteSecondary);
    }

    public bool TryEntryStrikeAssist(float damage, float rangeMeters)
    {
        if (!float.IsFinite(damage) || damage <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(damage));
        if (!float.IsFinite(rangeMeters) || rangeMeters <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(rangeMeters));
        if (_isRampage || _isDefeated || !IsInsideTree())
            return false;

        RefreshNearestEnemies(EnemyRefreshIntervalSeconds);
        Node3D? target = _nearestEnemyToPilot ?? _nearestEnemy;
        float rangeSquared = rangeMeters * rangeMeters;
        if (target is not null &&
            (!GodotObject.IsInstanceValid(target) ||
             !target.IsInsideTree() ||
             GlobalPosition.DistanceSquaredTo(target.GlobalPosition) > rangeSquared))
        {
            target = _nearestEnemy;
        }
        if (target is null ||
            !GodotObject.IsInstanceValid(target) ||
            !target.IsInsideTree() ||
            GlobalPosition.DistanceSquaredTo(target.GlobalPosition) > rangeSquared)
        {
            return false;
        }

        FaceDirection(target.GlobalPosition - GlobalPosition);
        Node? current = target;
        while (current is not null)
        {
            if (current is IDamageReceiver receiver && current != this)
            {
                receiver.ApplyDamage(damage);
                return true;
            }

            current = current.GetParent();
        }

        return false;
    }

    public void TriggerRampageProtocol()
    {
        if (_isRampage)
            return;

        if (_isPiloted)
        {
            TryUnfusePilot();
            EmitSignal(SignalName.PilotEjected);
        }

        _isRampage = true;
        _rampageTimeRemaining = RampageDurationSeconds;
        _rampageMaterial.SetShaderParameter("palette_mode", 1);
        EmitSignal(SignalName.RampageStarted);
    }

    public void TakeDamage(float amount) => ApplyDamage(amount);

    private void UpdateAutonomousGambit(float delta)
    {
        RefreshNearestEnemies(delta);

        _gambitRefreshRemaining -= delta;
        if (_gambitRefreshRemaining > 0.0f)
            return;

        _gambitRefreshRemaining = 0.5f;
        PlayerController pilot = _pilot
            ?? throw new InvalidOperationException("A.E.G.I.S. autonomy requires an assigned pilot.");
        AegisAutonomyTuning tuning = _coreSystem.AutonomyTuning;
        float pilotDistance = GlobalPosition.DistanceTo(pilot.GlobalPosition);
        bool pilotUnderAttack = _nearestEnemyToPilot is not null &&
            _nearestEnemyToPilot.GlobalPosition.DistanceTo(pilot.GlobalPosition) <=
            tuning.PilotProtectionRadius;
        int nearbyEnemyCount = CountRelevantEnemies(tuning.EngageRange, tuning.PilotProtectionRadius);
        float nearestEnemyDistance = _nearestEnemy is null
            ? float.PositiveInfinity
            : GlobalPosition.DistanceTo(_nearestEnemy.GlobalPosition);
        GambitContext context = new(
            1.0f,
            nearestEnemyDistance,
            nearbyEnemyCount,
            false,
            false,
            false,
            false,
            false,
            0)
        {
            NpcId = $"aegis:{GetInstanceId()}",
            AllyUnderAttack = pilotUnderAttack,
            PilotDistance = pilotDistance,
            AegisHasPilot = true,
            AegisNeedsRegroup = pilotDistance > tuning.RegroupDistance,
            AegisEngageRange = tuning.EngageRange,
            AegisFollowDistance = tuning.FollowDistance,
            CorePriorityModifier = _coreSystem.GetGambitPriorityModifier
        };
        _gambitSystem.TryExecuteBestForNpc(this, in context, this, out _);
    }

    private Vector3 GetAutonomousMovementDirection()
    {
        if (_pilot is null || !GodotObject.IsInstanceValid(_pilot))
            return Vector3.Zero;

        Vector3 targetPosition;
        switch (_currentGambit)
        {
            case GambitAction.AegisRegroup:
            case GambitAction.AegisFollowPilot:
                targetPosition = _pilot.GlobalPosition;
                break;
            case GambitAction.AegisDefendPilot:
                if (_nearestEnemyToPilot is null)
                    return Vector3.Zero;
                Vector3 threatDirection = _nearestEnemyToPilot.GlobalPosition - _pilot.GlobalPosition;
                threatDirection.Y = 0.0f;
                targetPosition = _pilot.GlobalPosition +
                    (threatDirection.LengthSquared() > Mathf.Epsilon
                        ? threatDirection.Normalized() * 2.8f
                        : Vector3.Zero);
                break;
            case GambitAction.AegisEngageThreat:
                if (_nearestEnemy is null)
                    return Vector3.Zero;
                targetPosition = _nearestEnemy.GlobalPosition;
                break;
            case GambitAction.AegisHoldPosition:
            default:
                return Vector3.Zero;
        }

        Vector3 direction = targetPosition - GlobalPosition;
        direction.Y = 0.0f;
        float distance = direction.Length();
        if (_currentGambit is GambitAction.AegisFollowPilot or GambitAction.AegisRegroup)
        {
            float desiredDistance = _currentGambit == GambitAction.AegisRegroup
                ? 3.5f
                : _coreSystem.AutonomyTuning.FollowDistance;
            if (distance <= desiredDistance)
                return Vector3.Zero;
        }
        else if (_currentGambit == GambitAction.AegisDefendPilot && distance <= 1.2f)
        {
            return Vector3.Zero;
        }
        else if (_currentGambit == GambitAction.AegisEngageThreat)
        {
            if (distance <= 5.0f)
            {
                if (_nearestEnemy is not null)
                    FireAtEnemyWhenReady(_nearestEnemy);
                FaceDirection(_nearestEnemy is null ? Vector3.Zero : _nearestEnemy.GlobalPosition - GlobalPosition);
                return Vector3.Zero;
            }
        }

        if (direction.LengthSquared() <= Mathf.Epsilon)
            return Vector3.Zero;
        direction = direction.Normalized();
        FaceDirection(direction);
        if (_currentGambit == GambitAction.AegisDefendPilot && _nearestEnemyToPilot is not null)
            FireAtEnemyWhenReady(_nearestEnemyToPilot);
        return direction;
    }

    private Vector3 GetPilotMovementDirection()
    {
        Vector2 input = Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        Vector3 direction = GlobalBasis * new Vector3(input.X, 0.0f, input.Y);
        direction.Y = 0.0f;
        if (direction.LengthSquared() <= Mathf.Epsilon)
            return Vector3.Zero;

        return direction.Normalized();
    }

    private void RefreshNearestEnemies(float delta)
    {
        _enemyRefreshRemaining -= delta;
        bool targetsAreValid =
            (_nearestEnemy is null || GodotObject.IsInstanceValid(_nearestEnemy)) &&
            (_nearestEnemyToPilot is null || GodotObject.IsInstanceValid(_nearestEnemyToPilot));
        if (_enemyRefreshRemaining > 0.0f && targetsAreValid)
            return;

        _enemyRefreshRemaining = EnemyRefreshIntervalSeconds;
        _nearestEnemy = null;
        _nearestEnemyToPilot = null;
        float nearestDistanceSquared = float.PositiveInfinity;
        float nearestPilotDistanceSquared = float.PositiveInfinity;
        Vector3 pilotPosition = _pilot is not null && GodotObject.IsInstanceValid(_pilot)
            ? _pilot.GlobalPosition
            : GlobalPosition;

        foreach (Node node in GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is not Node3D enemy || enemy == this ||
                !GodotObject.IsInstanceValid(enemy) || !enemy.IsInsideTree())
            {
                continue;
            }

            float aegisDistanceSquared = GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition);
            if (aegisDistanceSquared < nearestDistanceSquared)
            {
                nearestDistanceSquared = aegisDistanceSquared;
                _nearestEnemy = enemy;
            }

            float pilotDistanceSquared = pilotPosition.DistanceSquaredTo(enemy.GlobalPosition);
            if (pilotDistanceSquared < nearestPilotDistanceSquared)
            {
                nearestPilotDistanceSquared = pilotDistanceSquared;
                _nearestEnemyToPilot = enemy;
            }
        }
    }

    private int CountRelevantEnemies(float engageRange, float pilotProtectionRadius)
    {
        if (_pilot is null || !GodotObject.IsInstanceValid(_pilot))
            return 0;

        int count = 0;
        float engageRangeSquared = engageRange * engageRange;
        float protectionRadiusSquared = pilotProtectionRadius * pilotProtectionRadius;
        foreach (Node node in GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is not Node3D enemy || enemy == this ||
                !GodotObject.IsInstanceValid(enemy) || !enemy.IsInsideTree())
            {
                continue;
            }

            if (GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition) <= engageRangeSquared ||
                _pilot.GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition) <= protectionRadiusSquared)
            {
                count++;
            }
        }

        return count;
    }

    private Vector3 GetDirectionTo(Node3D? target)
    {
        if (target is null || !GodotObject.IsInstanceValid(target))
            return Vector3.Zero;

        Vector3 direction = target.GlobalPosition - GlobalPosition;
        direction.Y = 0.0f;
        if (direction.LengthSquared() <= Mathf.Epsilon)
            return Vector3.Zero;

        direction = direction.Normalized();
        FaceDirection(direction);
        return direction;
    }

    private void FaceDirection(Vector3 direction)
    {
        direction.Y = 0.0f;
        if (direction.LengthSquared() > Mathf.Epsilon)
            LookAt(GlobalPosition + direction, Vector3.Up);
    }

    private void OnHolsterStateChanged(int state)
    {
        Convergence.Binders.MechaWeaponHolsterState holsterState =
            (Convergence.Binders.MechaWeaponHolsterState)state;
        _isWeaponEquipped = holsterState == Convergence.Binders.MechaWeaponHolsterState.Equipped;
        if (holsterState is Convergence.Binders.MechaWeaponHolsterState.Holstered or
            Convergence.Binders.MechaWeaponHolsterState.Stowing)
        {
            _pendingPilotedWeaponFire = false;
            _pilotedWeaponTargetRoot = null;
        }
    }

    private void FirePilotedWeapon()
    {
        if (_weaponCooldownRemaining > 0.0f)
            return;

        Node3D? requestedTargetRoot = _pilotedWeaponTargetRoot;
        PlayerController? pilot = _pilot;
        if (requestedTargetRoot is null ||
            !GodotObject.IsInstanceValid(requestedTargetRoot) ||
            !requestedTargetRoot.IsInsideTree() ||
            pilot is null ||
            !GodotObject.IsInstanceValid(pilot) ||
            !pilot.IsInsideTree())
        {
            _pendingPilotedWeaponFire = false;
            _pilotedWeaponTargetRoot = null;
            return;
        }

        Node3D targetRoot = pilot.ResolveAegisTargetRootForFire();
        _pilotedWeaponTargetRoot = targetRoot;
        Vector3 origin = _camera.GlobalPosition;
        Vector3 destination = origin - _camera.GlobalBasis.Z * 80.0f;
        var query = PhysicsRayQueryParameters3D.Create(origin, destination);
        query.CollisionMask = CollisionMask;
        CollisionObject3D collisionRoot = targetRoot as CollisionObject3D ?? this;
        query.Exclude = new Godot.Collections.Array<Rid> { collisionRoot.GetRid() };
        Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count == 0)
        {
            _weaponCooldownRemaining = _loadoutStats.WeaponCooldownSeconds;
            return;
        }

        Node? target = hit["collider"].AsGodotObject() as Node;
        if (target is not null)
            ApplyWeaponDamage(target);
    }

    private void FireAtEnemyWhenReady(Node3D enemy)
    {
        if (_weaponCooldownRemaining > 0.0f ||
            !GodotObject.IsInstanceValid(enemy) ||
            GlobalPosition.DistanceTo(enemy.GlobalPosition) > 80.0f)
        {
            return;
        }

        ApplyWeaponDamage(enemy);
    }

    private void ApplyWeaponDamage(Node target)
    {
        Node? current = target;
        while (current is not null)
        {
            if (current is IDamageReceiver receiver && current != this)
            {
                CoreProfileDefinition core = _coreSystem.CurrentProfile;
                receiver.ApplyDamage(WeaponDamage * core.DamageMultiplier);
                _weaponCooldownRemaining = _loadoutStats.WeaponCooldownSeconds;
                return;
            }

            current = current.GetParent();
        }

        _weaponCooldownRemaining = _loadoutStats.WeaponCooldownSeconds;
    }

    private void EjectPilot()
    {
        if (_pilot is not null && GodotObject.IsInstanceValid(_pilot))
        {
            if (_isPiloted)
                TryUnfusePilot();
            _isRampage = false;
            EmitSignal(SignalName.RampageEnded);
            QueueFree();
            return;
        }

        PackedScene pilotScene = PilotScene
            ?? throw new InvalidOperationException(
                $"{nameof(PilotScene)} must be assigned before A.E.G.I.S. ejects its pilot.");
        Node parent = GetParent()
            ?? throw new InvalidOperationException("A.E.G.I.S. must have a parent to eject its pilot.");
        Node instance = pilotScene.Instantiate();
        if (instance is not PilotController pilot)
        {
            instance.Free();
            throw new InvalidOperationException(
                $"{nameof(PilotScene)} must instantiate a {nameof(PilotController)}.");
        }

        parent.AddChild(pilot);
        pilot.GlobalTransform = GlobalTransform;
        pilot.GlobalPosition += Vector3.Up * 2.0f;
        pilot.Velocity = Vector3.Up * 2.5f;
        _isRampage = false;
        EmitSignal(SignalName.RampageEnded);
        EmitSignal(SignalName.PilotEjected);
        QueueFree();
    }

    private void ValidateConfiguration()
    {
        if (!float.IsFinite(MaxHp) || MaxHp <= 0.0f)
            throw new InvalidOperationException($"{nameof(MaxHp)} must be a finite positive value.");
        if (!float.IsFinite(CurrentHp) || !float.IsFinite(Energy) || Energy < 0.0f)
            throw new InvalidOperationException("A.E.G.I.S. health and energy must be finite and energy non-negative.");
        if (!float.IsFinite(Speed) || Speed < 0.0f ||
            !float.IsFinite(RampageSpeed) || RampageSpeed < 0.0f)
        {
            throw new InvalidOperationException("A.E.G.I.S. movement speeds must be finite and non-negative.");
        }
    }
}
