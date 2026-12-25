using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Godot;
using ConquerOfDarkness;
using ConquerOfDarkness.Core;
using ConquerOfDarkness.Equipment;
using Convergence.Audio;
using Convergence.Binders;
using Convergence.Core;
using Sinerys.Combat;
using Sinerys.Visuals;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Systems;
using Sinerys.Vision.Combat;
using Sinerys.Vision.Core;
using Sinerys.Vision.Progression;
using Sinerys.Vision.Visuals.PointLineSystem;
using Convergence.Modes.Horde;
using Convergence.Player;
using Convergence.Visuals;
using Sinerys.Core.Persistence;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class PlayerController :
    CharacterBody3D,
    IDamageReceiver,
    ICombatDamageContextReceiver,
    IGambitActionExecutor
{
    public enum HarpoonMode
    {
        Climb,
        Attract,
        Escape
    }

    private const string GravitySetting = "physics/3d/default_gravity";
    private const string CameraCycleAction = "camera_cycle";
    private const string TacticalCameraAction = "tactical_camera";
    private const float ParryMicroHitstopSeconds = 0.05f;
    private const string MedkitAction = "medkit";
    private const string ArmorPatchAction = "armor_patch";
    private const string TacticalLidarAction = "tactical_lidar";
    private const int WallTraversalModeNone = 0;
    private const int WallTraversalModeRun = 1;
    private const int WallTraversalModeWalk = 2;
    private const float LockOnMaximumRange = 35.0f;
    private const float LockOnTurnSpeed = 8.0f;
    private const float MedkitUseDurationSeconds = 2.0f;
    private const float SmallMedkitHealing = 25.0f;
    private const float LargeMedkitHealing = 75.0f;
    private const float IronSkinHealingMultiplier = 1.2f;
    private const float ArmorPatchDamageMultiplier = 0.75f;
    private const float ArmorPatchDurationSeconds = 10.0f;
    private const float IronSkinArmorPatchDurationSeconds = 15.0f;
    private const double AegisSyncDoubleTapWindowSeconds = 0.3;
    private const double NoPendingAegisSyncTap = -1.0;
    public const int MaxMedkits = 3;
    public const int MaxArmorPatches = 2;
    private const string SmallMedkitItemId = "medkit_small";
    private const string LargeMedkitItemId = "medkit_large";
    private const string ArmorPatchItemId = "armor_patch";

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

    [Export(PropertyHint.Range, "0.05,1.0,0.05")]
    public float ParryWindowSeconds { get; set; } = 0.35f;

    [Export(PropertyHint.Range, "0.0,10000.0,1.0")]
    public float ParryCounterDamage { get; set; } = 25.0f;

    [Export]
    public StringName ParryAction { get; set; } = "parry";

    [Export(PropertyHint.Range, "1.0,100.0,1.0")]
    public float HarpoonRange { get; set; } = 30.0f;

    [Export(PropertyHint.Range, "0.0,10000.0,1.0")]
    public float HarpoonDamage { get; set; } = 15.0f;

    [Export(PropertyHint.Range, "0.1,10.0,0.1")]
    public float HarpoonCooldownSeconds { get; set; } = 1.0f;

    [Export(PropertyHint.Range, "1,20,1")]
    public int HitTriggerHitsRequired { get; set; } = 5;

    [Export(PropertyHint.Range, "1.0,20.0,0.5")]
    public float HitTriggerDamageMultiplier { get; set; } = 5.0f;

    [Export]
    public bool HasMagneticBoots { get; set; } = true;

    [Export(PropertyHint.Range, "1.0,2.0,0.05")]
    public float WallRunSpeedMultiplier { get; private set; } = 1.15f;

    [Export(PropertyHint.Range, "1.0,30.0,0.5")]
    public float MagneticStickForce { get; set; } = 10.0f;

    [Export(PropertyHint.Range, "0.1,5.0,0.1")]
    public float MountedShotRecoil { get; set; } = 0.75f;

    [Export]
    public StringName TransformAction { get; set; } = "transform";

    [Export]
    public StringName AegisSyncAction { get; set; } = "aegis_sync";

    [Export]
    public PackedScene? AegisScene { get; set; }

    [Export]
    public StringName HarpoonAction { get; set; } = "harpoon";

    [Export]
    public StringName HarpoonModeAction { get; set; } = "harpoon_mode";

    [Export(PropertyHint.Range, "1.0,100.0,1.0")]
    public float HarpoonAttractForce { get; set; } = 50.0f;

    [Export(PropertyHint.Range, "1.0,50.0,1.0")]
    public float HarpoonEscapeForce { get; set; } = 30.0f;

    public HarpoonMode CurrentHarpoonMode { get; private set; } = HarpoonMode.Climb;

    [Export]
    public StringName CrouchAction { get; set; } = "crouch";

    [Export]
    public StringName ReloadAction { get; set; } = "reload";

    [Export]
    public StringName MeleeAction { get; set; } = "melee";

    [Export]
    public StringName LockOnAction { get; set; } = "lock_aim";

    [Export]
    public StringName ThrowObjectAction { get; set; } = "throw_object";

    [Export(PropertyHint.Range, "0.5,20.0,0.1")]
    public float ObjectCarryDistance { get; set; } = 3.0f;

    [Export(PropertyHint.Range, "1.0,100.0,0.5")]
    public float ObjectThrowForce { get; set; } = 18.0f;

    [Export(PropertyHint.Range, "0.5,5.0,0.1")]
    public float MeleeRange { get; set; } = 2.2f;

    [Export(PropertyHint.Range, "1.0,500.0,1.0")]
    public float MeleeDamage { get; set; } = 30.0f;

    [Export]
    public NodePath TacticalCameraPath { get; set; } = new("TacticalCamera3D");

    [Export]
    public StringName PopulationProfileId { get; set; } = "npc_opt_rattrap";

    private float _gravity;
    private bool _teardownStarted;
    private SynerisAnchor? _synerisAnchor;
    private Camera3D? _camera;
    private Camera3D? _thirdPersonCamera;
    private UserSettingsManager? _userSettings;
    private DynamicCamera3D? _dynamicCamera;
    private TacticalCamera? _tacticalCamera;
    private CombatFeedbackController? _combatFeedback;
    private InkParticleSystem? _inkParticleSystem;
    private MutagenMutationVisual? _mutationVisual;
    private Node3D? _cameraPivot;
    private CollisionShape3D? _collisionShape;
    private CapsuleShape3D? _capsuleShape;
    private CapsuleShape3D? _standUpShape;
    private PhysicsShapeQueryParameters3D? _standUpQuery;
    private float _cameraBaseHOffset;
    private float _cameraBaseVOffset;
    private float _thirdPersonCameraBaseHOffset;
    private float _thirdPersonCameraBaseVOffset;
    private float _tacticalCameraBaseHOffset;
    private float _tacticalCameraBaseVOffset;
    private float _cameraShakeRemaining;
    private float _cameraShakeDuration;
    private float _cameraShakeIntensity;
    private float _cameraShakeTime;
    private float _baseCapsuleRadius;
    private float _crouchHeightRatio;
    private float _standingCameraHeight;
    private WeaponController? _weapon;
    private SymbiosisController? _symbiosisController;
    private Node3D? _symbiosisVisual;
    private AegisController? _aegisController;
    private double _aegisSyncTapTimeRemaining = NoPendingAegisSyncTap;
    private float _aegisSyncWindowRemaining;
    private float _aegisSyncCooldownRemaining;
    private float _aegisSlotCycleCooldownRemaining;
    private bool _aegisSyncStrikeConsumed;
    private bool _isFusedWithAegis;
    private EliteColossus? _mountedElite;
    private float _hitTriggerCharge;
    private float _climbProgress;
    private float _mountRecoil;
    private Vector3 _mountedRecoilOffset;
    private DualWieldController? _dualWield;
    private float _baseWeaponDamage;
    private float _mutagenDamageMultiplier = 1.0f;
    private float _mutagenMoveSpeedMultiplier = 1.0f;
    private float _hordeDamageMultiplier = 1.0f;
    private float _hordeIncomingDamageMultiplier = 1.0f;
    private float _hordeGravityMultiplier = 1.0f;
    private float _craftedDamageMultiplier = 1.0f;
    private float _craftedMoveSpeedMultiplier = 1.0f;
    private float _craftedArmorMultiplier = 1.0f;
    private float _shopDamageMultiplier = 1.0f;
    private float _permanentDamageMultiplier = 1.0f;
    private float _permanentMoveSpeedMultiplier = 1.0f;
    private float _aegisDamageMultiplier = 1.0f;
    private float _aegisMobilityMultiplier = 1.0f;
    private float _aegisDefenseMultiplier = 1.0f;
    private float _aegisSlotDamageMultiplier = 1.0f;
    private float _aegisSlotMobilityMultiplier = 1.0f;
    private float _aegisSlotDefenseMultiplier = 1.0f;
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
    private readonly ConsumableBuffs _activeBuffs = new();
    private readonly Dictionary<string, int> _consumableInventory = new(StringComparer.OrdinalIgnoreCase);
    private readonly OperatorStats _combatStats = new();
    private MitigationItemCatalog? _mitigationCatalog;
    private EquipmentItem? _equippedArmor;
    private EquipmentItem? _equippedHelmet;
    private MoralNodeSystem? _moralNode;
    private bool _friendlyFireVetoActive;
    private bool _isParrying;
    private float _parryTimer;
    private float _parryRecoveryRemaining;
    private float _directorVisualJitter;
    private float _horrorVisualJitter;
    private InputBuffer? _inputBuffer;
    private Vector2 _previousInput;
    private float _health = 100.0f;
    private float _coyoteTimeRemaining;
    private float _harpoonCooldownRemaining;
    private bool _isDead;
    private bool _isUsingMedkit;
    private bool _isCompletingMedkit;
    private bool _armorPatchUseInProgress;
    private string _medkitItemInUse = string.Empty;
    private float _medkitUseRemaining;
    private float _armorPatchRemaining;
    private int _lastDisplayedMedkitSeconds = -1;
    private int _lastDisplayedArmorSeconds = -1;
    private bool _isCrouching;
    private CameraMode _cameraMode = CameraMode.FirstPerson;
    private Node3D? _playerVisual;
    private AudioVariantPlayer3D? _fireSfx;
    private AudioVariantPlayer3D? _footstepSfx;
    private float _footstepTimer;
    private string _jumpActionName = string.Empty;
    private bool _spectrumVisorActive;
    private TacticalLidarScanner? _tacticalLidar;
    private float _baseTacticalLidarScanRange = 30.0f;
    private bool _tacticalLidarActive;
    private bool _lockOnActive;
    private Node3D? _lockOnTarget;
    private RigidBody3D? _heldObject;
    private int _wallTraversalMode;
    private static readonly StringName InputTag = new("player.movement");

    [Signal]
    public delegate void DamageTakenEventHandler(float amount, float health);

    [Signal]
    public delegate void DiedEventHandler();

    [Signal]
    public delegate void ParrySucceededEventHandler();

    [Signal]
    public delegate void ParryStartedEventHandler();

    [Signal]
    public delegate void AttackTelegraphStartedEventHandler();

    [Signal]
    public delegate void HarpoonModeChangedEventHandler(int mode);

    [Signal]
    public delegate void WallTraversalChangedEventHandler(int mode);

    [Signal]
    public delegate void MentalStabilityChangedEventHandler(float stability);

    [Signal]
    public delegate void AegisSlotChangedEventHandler(int slotIndex, string slotLabel, bool companionTarget);

    [Signal]
    public delegate void AegisSyncWindowChangedEventHandler(bool active);

    public float Health => _health;
    public WeaponController? CurrentWeapon => _weapon;
    public bool IsDead => _isDead;
    public bool IsCrouching => _isCrouching;
    public bool IsFusedWithAegis => _isFusedWithAegis;
    public AegisController? CurrentAegisController => GetValidAegisController();
    public FormState CurrentSymbiosisState =>
        _symbiosisController?.CurrentState ?? FormState.PilotHuman;
    public string CurrentAegisPresetName =>
        _symbiosisController?.AegisPresetName ?? "Piloto";
    public float AegisSyncWindowProgress
    {
        get
        {
            if (_aegisSyncWindowRemaining <= 0.0f)
                return 0.0f;
            float windowSeconds = AegisSyncSlotCatalog.Settings.WindowSeconds;
            return Mathf.Clamp(1.0f - _aegisSyncWindowRemaining / windowSeconds, 0.0f, 1.0f);
        }
    }

    internal void ApplyAegisSlotLoadout(float damageMultiplier, float mobilityMultiplier, float armorMultiplier)
    {
        if (!float.IsFinite(damageMultiplier) || damageMultiplier <= 0.0f ||
            !float.IsFinite(mobilityMultiplier) || mobilityMultiplier <= 0.0f ||
            !float.IsFinite(armorMultiplier) || armorMultiplier <= 0.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(damageMultiplier),
                "A.E.G.I.S. slot loadout multipliers must be finite and positive.");
        }

        if (Mathf.IsEqualApprox(_aegisSlotDamageMultiplier, damageMultiplier) &&
            Mathf.IsEqualApprox(_aegisSlotMobilityMultiplier, mobilityMultiplier) &&
            Mathf.IsEqualApprox(_aegisSlotDefenseMultiplier, armorMultiplier))
        {
            return;
        }

        _aegisSlotDamageMultiplier = damageMultiplier;
        _aegisSlotMobilityMultiplier = mobilityMultiplier;
        _aegisSlotDefenseMultiplier = armorMultiplier;
        if (!_teardownStarted && IsInsideTree())
            RefreshPermanentHordeUpgrades();
        UpdateWeaponDamage();
    }
    public bool IsAegisSyncPerfectWindow
    {
        get
        {
            if (_aegisSyncWindowRemaining <= 0.0f)
                return false;
            AegisSyncSettings settings = AegisSyncSlotCatalog.Settings;
            float elapsed = settings.WindowSeconds - _aegisSyncWindowRemaining;
            return elapsed >= settings.PerfectWindowStartSeconds &&
                   elapsed <= settings.PerfectWindowEndSeconds;
        }
    }
    public float MentalStability => _mentalStability;
    public bool FriendlyFireVetoActive => _friendlyFireVetoActive;
    public bool TacticalLidarActive => _tacticalLidarActive;
    public bool LockOnActive => _lockOnActive;
    public int CurrentWallTraversalMode => _wallTraversalMode;
    public Node3D? LockOnTarget => _lockOnTarget;
    public int CurrentMedkits =>
        GetStoredShopItemCount(SmallMedkitItemId) + GetStoredShopItemCount(LargeMedkitItemId);
    public int CurrentArmorPatches => GetStoredShopItemCount(ArmorPatchItemId);
    public bool IsUsingMedkit => _isUsingMedkit;
    public float MedkitUseTimeRemaining => _medkitUseRemaining;
    public float ArmorPatchTimeRemaining => _armorPatchRemaining;
    public int AvailableAdrenalineDoses => _moralNode?.AvailableAdrenalineDoses ?? 0;
    public ConsumableBuffs ActiveBuffs => _activeBuffs;
    public OperatorStats? DnaStats => _dnaStats;
    public float CurrentMovementSpeed =>
        MoveSpeed * _mutagenMoveSpeedMultiplier * _permanentMoveSpeedMultiplier *
        _aegisMobilityMultiplier * _aegisSlotMobilityMultiplier *
        _craftedMoveSpeedMultiplier *
        _dnaMovementSpeedMultiplier *
        (1.0f + _activeBuffs.MoveSpeedBoost) *
        (_equippedArmor?.MovementSpeedMultiplier ?? 1.0f) *
        (_isCrouching ? CrouchSpeedMultiplier : 1.0f);

    public bool IsHordeKnockbackImmune => _equippedArmor?.HordeKnockbackImmunity == true;
    public bool IsParrying => _isParrying;

    internal Vector3 GetMovementDirection(Vector2 input) =>
        (GlobalBasis * new Vector3(input.X, 0.0f, input.Y)).Normalized();

    private int GetWallTraversalMode(Vector2 input, bool onFloor)
    {
        if (!HasMagneticBoots || _isDead || _isUsingMedkit ||
            _mountedElite is not null || !IsOnWall() ||
            input.LengthSquared() <= 0.01f)
        {
            return WallTraversalModeNone;
        }

        if (Input.IsActionPressed(CrouchAction))
            return WallTraversalModeWalk;
        if (!onFloor && Input.IsActionPressed(JumpAction))
            return WallTraversalModeRun;
        return WallTraversalModeNone;
    }

    private bool TryGetWallTraversalVelocity(
        Vector2 input,
        int mode,
        float movementSpeed,
        out Vector3 wallVelocity)
    {
        wallVelocity = Vector3.Zero;
        Vector3 wallNormal = GetWallNormal().Normalized();
        Vector3 wallUp = Vector3.Up.Slide(wallNormal).Normalized();
        if (wallNormal.LengthSquared() <= 0.0001f ||
            wallUp.LengthSquared() <= 0.0001f)
        {
            return false;
        }

        Vector3 wallRight = wallNormal.Cross(wallUp).Normalized();
        if (wallRight.Dot(GlobalBasis.X) < 0.0f)
            wallRight = -wallRight;

        Vector3 direction;
        float speed = movementSpeed;
        if (mode == WallTraversalModeWalk)
        {
            direction = wallRight * input.X - wallUp * input.Y;
        }
        else
        {
            float alongWall = Mathf.Abs(input.X) >= Mathf.Abs(input.Y)
                ? input.X
                : -input.Y;
            if (Mathf.Abs(alongWall) <= 0.1f)
                return false;
            direction = wallRight * Mathf.Sign(alongWall);
            speed *= WallRunSpeedMultiplier;
        }

        if (direction.LengthSquared() <= 0.0001f)
            return false;

        wallVelocity = direction.Normalized() * speed -
            wallNormal * MagneticStickForce;
        return true;
    }

    private void SetWallTraversalMode(int mode)
    {
        if (_wallTraversalMode == mode)
            return;

        _wallTraversalMode = mode;
        EmitSignal(SignalName.WallTraversalChanged, mode);
    }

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

    public bool UseMedkit()
    {
        if (_isDead || _isUsingMedkit || _mountedElite is not null || _health >= MaxHealth)
            return false;

        string itemId = GetStoredShopItemCount(SmallMedkitItemId) > 0
            ? SmallMedkitItemId
            : GetStoredShopItemCount(LargeMedkitItemId) > 0
                ? LargeMedkitItemId
                : string.Empty;
        if (itemId.Length == 0)
            return false;

        _isUsingMedkit = true;
        _medkitItemInUse = itemId;
        _medkitUseRemaining = MedkitUseDurationSeconds;
        _lastDisplayedMedkitSeconds = -1;
        Velocity = new Vector3(0.0f, Velocity.Y, 0.0f);
        _inputBuffer?.Consume("fire");
        _inputBuffer?.Consume(_jumpActionName);
        RefreshConsumableHud();
        GD.Print("[Player] Usando botiquín: no puede moverse ni disparar durante 2 segundos.");
        return true;
    }

    public async void UseArmorPatch()
    {
        if (_isDead || _armorPatchUseInProgress ||
            GetStoredShopItemCount(ArmorPatchItemId) <= 0)
        {
            return;
        }

        _armorPatchUseInProgress = true;
        try
        {
            if (!await LootRewardManager.Instance.TryConsumeShopItemAsync(ArmorPatchItemId))
            {
                GD.PushWarning("[Player] Armor patch could not be consumed; no armor buff was applied.");
                return;
            }

            if (!IsAliveInTree || _isDead)
                return;
            bool ironSkin = FindHordeLootSystem()?.HasPassive("IronSkin") == true;
            _armorPatchRemaining = ironSkin
                ? IronSkinArmorPatchDurationSeconds
                : ArmorPatchDurationSeconds;
            _lastDisplayedArmorSeconds = -1;
            RefreshConsumableHud();
            GD.Print($"[Player] Placa activa por {_armorPatchRemaining:0} segundos.");
        }
        finally
        {
            _armorPatchUseInProgress = false;
        }
    }

    private int GetStoredShopItemCount(string itemId)
    {
        SaveManager saveManager = GetNodeOrNull<SaveManager>("/root/SaveManager")
            ?? throw new InvalidOperationException("Player requires the SaveManager autoload.");
        Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
        inventory.TryGetValue($"shop_item:{itemId}", out int count);
        if (count < 0)
            throw new InvalidOperationException($"Shop inventory count for '{itemId}' is invalid.");
        return count;
    }

    public override void _Ready()
    {
        AegisSyncSlotCatalog.EnsureLoaded();
        if (!float.IsFinite(ParryWindowSeconds) || ParryWindowSeconds <= 0.0f ||
            !float.IsFinite(ParryCounterDamage) || ParryCounterDamage < 0.0f ||
            HitTriggerHitsRequired <= 0 ||
            !float.IsFinite(HitTriggerDamageMultiplier) || HitTriggerDamageMultiplier < 1.0f ||
            !float.IsFinite(MagneticStickForce) || MagneticStickForce <= 0.0f ||
            !float.IsFinite(MountedShotRecoil) || MountedShotRecoil <= 0.0f)
        {
            throw new InvalidOperationException("Parry window and counter damage settings are invalid.");
        }

        if (!InputMap.HasAction(ParryAction))
        {
            throw new InvalidOperationException(
                $"Player parry input action '{ParryAction}' is not configured in the Input Map.");
        }
        if (!InputMap.HasAction(TransformAction) ||
            !InputMap.HasAction(HarpoonAction) ||
            !InputMap.HasAction(HarpoonModeAction) ||
            !InputMap.HasAction(AegisSyncAction) ||
            !InputMap.HasAction(CameraCycleAction) ||
            !InputMap.HasAction(TacticalCameraAction) ||
            !InputMap.HasAction(MedkitAction) ||
            !InputMap.HasAction(ArmorPatchAction) ||
            !InputMap.HasAction(TacticalLidarAction))
        {
            throw new InvalidOperationException(
                "Player actions are missing from the Input Map.");
        }
        if (!float.IsFinite(HarpoonRange) || HarpoonRange <= 0.0f ||
            !float.IsFinite(HarpoonDamage) || HarpoonDamage < 0.0f ||
            !float.IsFinite(HarpoonCooldownSeconds) || HarpoonCooldownSeconds <= 0.0f ||
            !float.IsFinite(HarpoonAttractForce) || HarpoonAttractForce <= 0.0f ||
            !float.IsFinite(HarpoonEscapeForce) || HarpoonEscapeForce <= 0.0f)
        {
            throw new InvalidOperationException("Harpoon range, damage, or cooldown settings are invalid.");
        }

        _baseMaxHealth = MaxHealth;
        _jumpActionName = JumpAction.ToString();
        _health = Mathf.Max(1.0f, MaxHealth);
        AddToGroup("Player");
        AddToGroup("Operators");
        _gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        _synerisAnchor = GetTree().GetFirstNodeInGroup("SynerisAnchor") as SynerisAnchor;
        _camera = GetNodeOrNull<Camera3D>("CameraPivot/Camera3D");
        _userSettings = GetTree().Root.GetNodeOrNull<UserSettingsManager>("UserSettingsManager");
        _dynamicCamera = GetNodeOrNull<DynamicCamera3D>("DynamicCamera3D");
        _thirdPersonCamera = GetNodeOrNull<Camera3D>("DynamicCamera3D/SpringArm3D/Camera3D");
        _tacticalCamera = GetNodeOrNull<TacticalCamera>(TacticalCameraPath);
        _inkParticleSystem = GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem");
        _mutationVisual = GetNodeOrNull<MutagenMutationVisual>("MutagenMutationVisual");
        _playerVisual = GetNodeOrNull<Node3D>("PlayerVisual");
        _fireSfx = GetNodeOrNull<AudioVariantPlayer3D>("FireSfx");
        _footstepSfx = GetNodeOrNull<AudioVariantPlayer3D>("FootstepSfx");
        _cameraPivot = GetNodeOrNull<Node3D>("CameraPivot");
        _combatFeedback = new CombatFeedbackController
        {
            Name = "CombatFeedbackController",
            CameraAnchor = _camera
        };
        AddChild(_combatFeedback);
        ParrySucceeded -= OnParrySucceededFeedback;
        ParrySucceeded += OnParrySucceededFeedback;
        _cameraBaseHOffset = _camera?.HOffset ?? 0.0f;
        _cameraBaseVOffset = _camera?.VOffset ?? 0.0f;
        _thirdPersonCameraBaseHOffset = _thirdPersonCamera?.HOffset ?? 0.0f;
        _thirdPersonCameraBaseVOffset = _thirdPersonCamera?.VOffset ?? 0.0f;
        _tacticalCameraBaseHOffset = _tacticalCamera?.HOffset ?? 0.0f;
        _tacticalCameraBaseVOffset = _tacticalCamera?.VOffset ?? 0.0f;
        _symbiosisController = GetNodeOrNull<SymbiosisController>("SymbiosisController")
            ?? throw new InvalidOperationException("Player requires a SymbiosisController child node.");
        _symbiosisVisual = GetNodeOrNull<Node3D>("SymbiosisVisual");
        _collisionShape = GetNodeOrNull<CollisionShape3D>("CollisionShape3D");
        if (_collisionShape?.Shape is not CapsuleShape3D capsule)
            throw new InvalidOperationException(
                "PlayerController requires a CapsuleShape3D at CollisionShape3D.");

        _capsuleShape = (CapsuleShape3D)capsule.Duplicate();
        _collisionShape.Shape = _capsuleShape;
        _baseCapsuleRadius = _capsuleShape.Radius;
        StandHeight = Mathf.Max(StandHeight, _capsuleShape.Radius * 2.0f);
        CrouchHeight = Mathf.Clamp(CrouchHeight, _capsuleShape.Radius * 2.0f, StandHeight);
        _crouchHeightRatio = CrouchHeight / StandHeight;
        _capsuleShape.Height = StandHeight;
        _standUpShape = (CapsuleShape3D)_capsuleShape.Duplicate();
        _standUpQuery = new PhysicsShapeQueryParameters3D
        {
            Shape = _standUpShape,
            Exclude = new Godot.Collections.Array<Rid> { GetRid() },
            CollideWithAreas = false,
            CollideWithBodies = true
        };
        _collisionShape.Position = new Vector3(
            _collisionShape.Position.X,
            StandHeight * 0.5f,
            _collisionShape.Position.Z);
        _tacticalLidar = new TacticalLidarScanner
        {
            Name = "TacticalLidarScanner",
            Position = new Vector3(0.0f, StandHeight * 0.5f, 0.0f),
            ScanningEnabled = false
        };
        _baseTacticalLidarScanRange = _tacticalLidar.ScanRange;
        _tacticalLidar.SetExcludedCollisionObject(this);
        AddChild(_tacticalLidar);
        _standingCameraHeight = _cameraPivot?.Position.Y ?? StandHeight * 0.9f;
        _weapon = _camera?.GetNodeOrNull<WeaponController>("WeaponController");
        if (_weapon is not null)
            _weapon.Fired += OnWeaponFired;
        Died += OnPlayerDied;
        _baseWeaponDamage = _weapon?.Damage ?? 0.0f;
        PlayerProgressStore progressStore = GetNodeOrNull<PlayerProgressStore>("/root/PlayerProgressStore")
            ?? throw new InvalidOperationException("Player requires the PlayerProgressStore autoload.");
        CoreProfileDefinition coreProfile = AegisCoreSystem.GetProfile(
            progressStore.CurrentProgress.CoreMutagenProfile);
        _aegisDamageMultiplier = coreProfile.DamageMultiplier;
        _aegisMobilityMultiplier = coreProfile.MobilityMultiplier;
        _aegisDefenseMultiplier = coreProfile.DefenseMultiplier;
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
        _mitigationCatalog = MitigationItemCatalog.Load();
        if (!_mitigationCatalog.TryGetConsumable("item_dea_adrenaline", out ConsumableItem? adrenaline) ||
            adrenaline is null)
        {
            throw new InvalidDataException("Mitigation catalog is missing item_dea_adrenaline.");
        }
        _moralNode = new MoralNodeSystem();
        _moralNode.Configure(adrenaline);
        AddChild(_moralNode);
        _moralNode.EvaluateStability(_mentalStability);
        RefreshConsumableHud();
        Orchestrator eventBus = Orchestrator.Instance
            ?? throw new InvalidOperationException("Player requires the Orchestrator event bus.");
        eventBus.PermanentBossRewardPublished += OnPermanentBossRewardPublished;
        Input.MouseMode = Input.MouseModeEnum.Captured;
        SetCameraMode(_cameraMode);
        EmitSignal(SignalName.HarpoonModeChanged, (int)CurrentHarpoonMode);
    }

    // True once teardown has begun. Post-teardown continuations (async shop
    // consumption, deferred HUD refreshes) must bail out instead of touching
    // native state on a disposed GodotObject (ObjectDisposedException in the
    // SaveData test teardown).
    // NOTE: GodotObject.IsInstanceValid(this) throws ObjectDisposedException
    // once the native instance is freed, so it can never be used to probe
    // our own disposal. The managed flag (set first thing in _ExitTree) plus
    // IsInsideTree() are the only safe probes.
    // Managed teardown flag: safe to read after disposal (plain bool field,
    // no native call). Cross-system guards (CombatPatternBinder) poll this
    // instead of probing native state on a possibly-freed instance.
    internal bool IsTeardownStarted => _teardownStarted;

    private bool IsTeardownActive => _teardownStarted;

    private bool IsAliveInTree => !IsTeardownActive && IsInsideTree();

    public override void _ExitTree()
    {
        _teardownStarted = true;
        AIOrchestrator.Instance?.CombatPatterns?.ForgetPlayer(this);
        CancelPendingAegisSync();
        if (_aegisController is not null && GodotObject.IsInstanceValid(_aegisController))
        {
            _aegisController.HpDepleted -= OnAegisUnavailable;
            _aegisController.RampageStarted -= OnAegisUnavailable;
            _aegisController.DetachPilot(this);
        }
        if (_weapon is not null && GodotObject.IsInstanceValid(_weapon))
            _weapon.Fired -= OnWeaponFired;
        ParrySucceeded -= OnParrySucceededFeedback;
        Died -= OnPlayerDied;
        if (_mountedElite is not null && GodotObject.IsInstanceValid(_mountedElite))
            _mountedElite.OnPilotDismount(this);
        if (_spectrumVisorActive)
            BreachAnomalyEffects.Instance?.SetSpectrumVisorActive(this, false);
        if (Orchestrator.Instance is { } eventBus && GodotObject.IsInstanceValid(eventBus))
            eventBus.PermanentBossRewardPublished -= OnPermanentBossRewardPublished;
    }

    private void OnWeaponFired(Vector3 origin, Vector3 direction)
    {
        _fireSfx?.PlayRandom();
        GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem")?.Emit(origin, direction, 4);
        AddCameraShake(0.018f, 0.07f);
    }

    private void OnParrySucceededFeedback()
    {
        _combatFeedback?.TriggerParryMicroHitstop(
            ParryMicroHitstopSeconds,
            Vector3.Back,
            0.35f);
        AddCameraShake(0.10f, 0.12f);
    }

    public void NotifyIncomingAttack()
    {
        if (!_isDead)
            EmitSignal(SignalName.AttackTelegraphStarted);
    }

    public void TriggerLastHitFeedback()
    {
        _combatFeedback?.TriggerLastHitFeedback();
        AddCameraShake(0.12f, 0.16f);
    }

    public void AddCameraShake(float intensity, float duration)
    {
        if (!float.IsFinite(intensity) || intensity < 0.0f ||
            !float.IsFinite(duration) || duration <= 0.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(intensity), "Camera shake values are invalid.");
        }

        _cameraShakeIntensity = Mathf.Max(_cameraShakeIntensity, intensity);
        _cameraShakeDuration = Mathf.Max(_cameraShakeDuration, duration);
        _cameraShakeRemaining = Mathf.Max(_cameraShakeRemaining, duration);
    }

    private void OnPlayerDied()
    {
        GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem")?.Emit(
            GlobalPosition,
            Vector3.Up,
            32);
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

    public void SetHordeMutatorModifiers(
        float outgoingDamageMultiplier,
        float incomingDamageMultiplier,
        float gravityMultiplier)
    {
        ValidateMultiplier(outgoingDamageMultiplier, nameof(outgoingDamageMultiplier));
        ValidateMultiplier(incomingDamageMultiplier, nameof(incomingDamageMultiplier));
        ValidateMultiplier(gravityMultiplier, nameof(gravityMultiplier));
        _hordeDamageMultiplier = outgoingDamageMultiplier;
        _hordeIncomingDamageMultiplier = incomingDamageMultiplier;
        _hordeGravityMultiplier = gravityMultiplier;
        UpdateWeaponDamage();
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

        bool stabilityChanged = _mentalStability != stability;
        bool fractured = stability < 0.40f;
        if (!stabilityChanged && _isFractured == fractured)
            return;

        _mentalStability = stability;
        _isFractured = fractured;
        RefreshDnaStats();
        if (stabilityChanged)
        {
            EmitSignal(SignalName.MentalStabilityChanged, stability);
            _moralNode?.EvaluateStability(stability);
        }
    }

    public void SetFractured(bool fractured)
    {
        _isFractured = fractured;
        RefreshDnaStats();
    }

    public void StartParry()
    {
        if (_isDead || _isParrying || _parryRecoveryRemaining > 0.0f)
            return;

        AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerAction(
            this,
            CombatPatternAction.Parry);
        _isParrying = true;
        _parryTimer = ParryWindowSeconds;
        EmitSignal(SignalName.ParryStarted);
        GD.Print("[Player] Parry iniciado.");
    }

    public bool TryParryIncomingAttack(EnemyController attacker)
    {
        ArgumentNullException.ThrowIfNull(attacker);
        if (!_isParrying || _isDead || !GodotObject.IsInstanceValid(attacker))
            return false;

        _isParrying = false;
        _parryTimer = 0.0f;
        attacker.PlayImpactSfx();
        GD.Print("[Player] ¡PARRY EXITOSO!");
        FindHordeLootSystem()?.OnParry();
        EmitSignal(SignalName.ParrySucceeded);
        AIOrchestrator.Instance?.CombatPatterns?.RecordPerfectParry(this);

        if (ParryCounterDamage > 0.0f && attacker.CurrentHealth > 0.0f)
        {
            attacker.ApplyDamage(ParryCounterDamage);
            AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerHit(this, attacker);
            GD.Print("[Player] ¡COUNTER! Daño extra al enemigo.");
            FindHordeLootSystem()?.OnCounter();
        }

        return true;
    }

    public float CalculateCriticalChance(float baseCriticalChance, bool paranoiaGambitActive) =>
        CombatMitigationEngine.CalculateParanoiaCriticalChance(
            baseCriticalChance,
            GetCombatStats(),
            _mentalStability,
            paranoiaGambitActive);

    public void SetInsideBreach(bool insideBreach) => _isInsideBreach = insideBreach;

    public void SetFriendlyFireVeto(bool active) => _friendlyFireVetoActive = active;

    public void SetTacticalLidarActive(bool active)
    {
        _tacticalLidar ??= GetNodeOrNull<TacticalLidarScanner>("TacticalLidarScanner")
            ?? throw new InvalidOperationException("Player tactical LIDAR is not initialized.");
        _tacticalLidarActive = active;
        _tacticalLidar.ScanningEnabled = active;
        if (active)
            _tacticalLidar.Scan();
    }

    public void ApplyHordeKnockback(Vector3 impulse)
    {
        if (!float.IsFinite(impulse.X) || !float.IsFinite(impulse.Y) ||
            !float.IsFinite(impulse.Z))
            throw new ArgumentOutOfRangeException(nameof(impulse));
        if (!IsHordeKnockbackImmune)
            Velocity += impulse;
    }

    public void SetSpectrumVisorActive(bool active)
    {
        if (_spectrumVisorActive == active)
            return;
        BreachAnomalyEffects anomalyEffects = BreachAnomalyEffects.Instance
            ?? throw new InvalidOperationException("Breach anomaly effects are not initialized.");
        anomalyEffects.SetSpectrumVisorActive(this, active);
        _spectrumVisorActive = active;
    }

    public void SetDirectorVisualJitter(float jitter)
    {
        if (!float.IsFinite(jitter) || jitter is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(jitter));
        _directorVisualJitter = jitter;
        if (_dnaStats is { } stats)
            UpdateDnaVisualInstability(stats.VisualInstabilityFactor);
    }

    public void SetHorrorVisualJitter(float jitter)
    {
        if (!float.IsFinite(jitter) || jitter is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(jitter));
        _horrorVisualJitter = jitter;
        if (_dnaStats is { } stats)
            UpdateDnaVisualInstability(stats.VisualInstabilityFactor);
    }

    public void ApplyQuantumDamage(float amount) =>
        ApplyDamageOfType(amount, CombatDamageTypes.Quantum);

    public void ApplyBreachDamage(float amount) =>
        ApplyDamageOfType(amount, CombatDamageTypes.Breach);

    public void ApplySonicSanityDrain(float amount) =>
        ApplyDamageOfType(amount, CombatDamageTypes.SonicSanityDrain);

    public void DrainMentalStability(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount));
        SetMentalStability(Mathf.Max(0.0f, _mentalStability - amount / 100.0f));
    }

    public void ApplyDamageFrom(float amount, Node3D? source, string damageType = CombatDamageTypes.Physical)
    {
        ValidateDnaDamageAmount(amount);
        if (amount > 0.0f &&
            damageType == CombatDamageTypes.Physical &&
            source is not null &&
            GodotObject.IsInstanceValid(source) &&
            FindEnemyController(source) is { } attacker &&
            TryParryIncomingAttack(attacker))
        {
            return;
        }

        if (!MoralNodeSystem.IsFriendlyFireBlocked(source, this))
            ApplyDamageOfType(amount, damageType);
    }

    public void ApplyDamageContext(CombatDamageContext context)
    {
        ApplyDamageFrom(context.Amount, context.Source, context.DamageType);
    }

    public void GrantConsumable(string itemId, int quantity = 1)
    {
        if (quantity <= 0)
            throw new ArgumentOutOfRangeException(nameof(quantity));
        ConsumableItem item = GetConsumable(itemId);
        _consumableInventory.TryGetValue(item.ItemId, out int currentQuantity);
        _consumableInventory[item.ItemId] = checked(currentQuantity + quantity);
        if (string.Equals(item.ItemId, "item_dea_adrenaline", StringComparison.OrdinalIgnoreCase))
            _moralNode?.GrantAdrenalineDoses(quantity);
    }

    public bool TryUseConsumable(string itemId)
    {
        ConsumableItem item = GetConsumable(itemId);
        if (!_consumableInventory.TryGetValue(item.ItemId, out int quantity) || quantity <= 0)
            return false;

        if (quantity == 1)
            _consumableInventory.Remove(item.ItemId);
        else
            _consumableInventory[item.ItemId] = quantity - 1;
        if (string.Equals(item.ItemId, "item_dea_adrenaline", StringComparison.OrdinalIgnoreCase))
            _moralNode?.RecordAdrenalineDoseUsed();
        ApplyConsumable(item);
        return true;
    }

    public void EquipEquipment(string itemId)
    {
        MitigationItemCatalog catalog = _mitigationCatalog
            ?? throw new InvalidOperationException("Player mitigation catalog is not initialized.");
        if (!catalog.TryGetEquipment(itemId, out EquipmentItem? item) || item is null)
            throw new KeyNotFoundException($"Equipment '{itemId}' is not present in the mitigation catalog.");

        bool canEquipAsArmor = item.BallisticProtection > 0.0f ||
                               item.SlashProtection > 0.0f ||
                               item.QuantumResistance > 0.0f ||
                               item.ImpactProtection > 0.0f ||
                               item.StfSolidificationThreshold > 0.0f ||
                               item.StfDamageMitigation > 0.0f;
        if (!canEquipAsArmor && !item.SonicImmunity)
            throw new InvalidDataException($"Equipment '{itemId}' does not provide a supported combat effect.");
        if (canEquipAsArmor)
        {
            _equippedArmor = catalog.CreateEquipmentRuntimeInstance(itemId);
            RefreshPermanentHordeUpgrades();
        }
        if (item.SonicImmunity)
            _equippedHelmet = catalog.CreateEquipmentRuntimeInstance(itemId);
    }

    internal void ConsumeConsumable(ConsumableItem item) => ApplyConsumable(item);

    internal bool TryConsumeGrantedConsumable(ConsumableItem item)
    {
        if (!_consumableInventory.TryGetValue(item.ItemId, out int quantity) || quantity <= 0)
            return false;

        if (quantity == 1)
            _consumableInventory.Remove(item.ItemId);
        else
            _consumableInventory[item.ItemId] = quantity - 1;
        ApplyConsumable(item);
        return true;
    }

    private void ApplyConsumable(ConsumableItem item)
    {
        Heal(item.HealthRestore);
        if (item.SanityRestore > 0.0f)
            SetMentalStability(Mathf.Clamp(_mentalStability + item.SanityRestore / 100.0f, 0.0f, 1.0f));
        if (_activeBuffs.Apply(item))
        {
            RefreshPermanentHordeUpgrades();
            UpdateDnaVisualInstability(_dnaStats?.VisualInstabilityFactor ?? 0.0f);
            GD.Print($"[PlayerController] Applied consumable buff: {item.Name}.");
        }
    }

    private async void CompleteMedkitUseAsync()
    {
        string itemId = _medkitItemInUse;
        try
        {
            if (_isDead || _health >= MaxHealth || itemId.Length == 0)
                return;
            if (!await LootRewardManager.Instance.TryConsumeShopItemAsync(itemId))
            {
                GD.PushWarning($"[Player] Could not consume '{itemId}'; no healing was applied.");
                return;
            }
            if (!IsAliveInTree)
                return;

            float healing = itemId == SmallMedkitItemId
                ? SmallMedkitHealing
                : LargeMedkitHealing;
            if (FindHordeLootSystem()?.HasPassive("IronSkin") == true)
                healing *= IronSkinHealingMultiplier;
            float appliedHealing = Heal(healing);
            GD.Print($"[Player] Botiquín aplicado: +{appliedHealing:0.#} HP.");
        }
        finally
        {
            // The instance may already be freed (test/scene teardown): plain
            // managed field writes are safe, but native calls are not.
            _isUsingMedkit = false;
            _isCompletingMedkit = false;
            _medkitItemInUse = string.Empty;
            _medkitUseRemaining = 0.0f;
            if (IsAliveInTree)
                RefreshConsumableHud();
        }
    }

    private void RefreshConsumableHud()
    {
        if (!IsAliveInTree)
            return;

        if (GetTree().GetFirstNodeInGroup("HUDLayer") is HUDLayer hud)
        {
            int medkitSeconds = _isUsingMedkit
                ? Mathf.CeilToInt(_medkitUseRemaining)
                : 0;
            hud.SetConsumables(
                CurrentMedkits,
                CurrentArmorPatches,
                medkitSeconds,
                Mathf.CeilToInt(_armorPatchRemaining));
        }
    }

    private ConsumableItem GetConsumable(string itemId)
    {
        MitigationItemCatalog catalog = _mitigationCatalog
            ?? throw new InvalidOperationException("Player mitigation catalog is not initialized.");
        if (!catalog.TryGetConsumable(itemId, out ConsumableItem? item) || item is null)
            throw new KeyNotFoundException($"Consumable '{itemId}' is not present in the mitigation catalog.");
        return item;
    }

    public void ApplyBiologicalToxinDamage(float amount)
    {
        ValidateDnaDamageAmount(amount);
        if (_dnaStats?.IsBiologicalToxinImmune != true)
            ApplyUnmitigatedHealthDamage(amount);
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
        MaxHealth = (_baseMaxHealth + vitalityRank * 10.0f) *
                    _dnaMaxHealthMultiplier *
                    _aegisDefenseMultiplier *
                    _aegisSlotDefenseMultiplier *
                    (1.0f + _activeBuffs.MaxHpBuffPercentage);
        if (vitalityRank > _appliedVitalityRank)
            _health = Mathf.Min(MaxHealth, _health + MaxHealth - previousMaxHealth);
        else
            _health = Mathf.Min(_health, MaxHealth);

        _appliedVitalityRank = vitalityRank;
        _permanentDamageMultiplier = global.GetPermanentDamageMultiplier();
        _permanentMoveSpeedMultiplier = global.GetPermanentMoveSpeedMultiplier();
        SaveManager saveManager = GetNodeOrNull<SaveManager>("/root/SaveManager")
            ?? throw new InvalidOperationException("Player requires the SaveManager autoload.");
        Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
        _craftedDamageMultiplier = GetCraftMultiplier(inventory, "damage", 0.20f);
        _craftedMoveSpeedMultiplier = GetCraftMultiplier(inventory, "speed", 0.10f);
        int armorRank = GetCraftRank(inventory, "armor");
        _craftedArmorMultiplier = 1.0f / (1.0f + armorRank * 0.15f);
        bool basicDamageUpgrade = HasShopItem(inventory, "upgrade_damage_basic") ||
                                  HasShopItem(inventory, "ammo_basic");
        bool rifleDamageUpgrade = HasShopItem(inventory, "upgrade_damage_rifle") ||
                                  HasShopItem(inventory, "ammo_rifle");
        _shopDamageMultiplier = 1.0f +
            (basicDamageUpgrade ? 0.10f : 0.0f) +
            (rifleDamageUpgrade ? 0.15f : 0.0f);
        if (_tacticalLidar is not null)
        {
            bool lidarUpgrade = HasShopItem(inventory, "upgrade_lidar_range") ||
                                HasShopItem(inventory, "field_scanner");
            _tacticalLidar.ScanRange = _baseTacticalLidarScanRange *
                (lidarUpgrade ? 1.20f : 1.0f);
        }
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
        {
            _weapon.Damage = _baseWeaponDamage *
                _mutagenDamageMultiplier *
                _aegisDamageMultiplier *
                _aegisSlotDamageMultiplier *
                _permanentDamageMultiplier *
                _shopDamageMultiplier *
                _hordeDamageMultiplier *
                _craftedDamageMultiplier;
        }
    }

    private static bool HasShopItem(Dictionary<string, int> inventory, string itemId)
    {
        inventory.TryGetValue($"shop_item:{itemId}", out int count);
        if (count < 0)
            throw new InvalidOperationException($"Shop inventory count for '{itemId}' is invalid.");
        return count > 0;
    }

    private void ApplyDnaMitigatedDamage(float amount, float resistance)
    {
        ValidateDnaDamageAmount(amount);
        ApplyUnmitigatedHealthDamage(amount * (1.0f - Mathf.Clamp(resistance, 0.0f, 1.0f)));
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
        instability = Mathf.Clamp(
            instability + _directorVisualJitter + _horrorVisualJitter,
            0.0f,
            1.0f) *
                      (1.0f - _activeBuffs.HudJitterReduction);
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
        ApplyDamageOfType(amount, CombatDamageTypes.Physical);
    }

    internal void ApplyLethalFallDamage()
    {
        ApplyUnmitigatedHealthDamage(Mathf.Max(_health, 1.0f));
    }

    private void ApplyUnmitigatedHealthDamage(float amount)
    {
        if (amount <= 0.0f || _isDead)
            return;

        _health = Mathf.Max(0.0f, _health - amount);
        EmitSignal(SignalName.DamageTaken, amount, _health);
        if (_health <= 0.0f)
        {
            _isDead = true;
            EmitSignal(SignalName.Died);
        }
    }

    public void ApplyDamageOfType(float amount, string damageType)
    {
        ValidateDnaDamageAmount(amount);
        if (amount == 0.0f || _isDead)
            return;

        float finalDamage = CombatMitigationEngine.CalculateFinalDamage(
            amount,
            damageType,
            GetCombatStats(),
            _equippedArmor,
            _equippedHelmet,
            _activeBuffs,
            _mentalStability);
        if (finalDamage > 0.0f)
            AIOrchestrator.Instance?.CombatPatterns?.ResetPerfectParryStreak(this);

        if (string.Equals(damageType, CombatDamageTypes.Mental, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(damageType, CombatDamageTypes.Panic, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                damageType,
                CombatDamageTypes.SonicSanityDrain,
                StringComparison.OrdinalIgnoreCase))
        {
            SetMentalStability(Mathf.Max(0.0f, _mentalStability - finalDamage / 100.0f));
            return;
        }

        float armorPatchMultiplier = _armorPatchRemaining > 0.0f
            ? ArmorPatchDamageMultiplier
            : 1.0f;
        finalDamage *= _craftedArmorMultiplier * _hordeIncomingDamageMultiplier *
                       armorPatchMultiplier;
        _health = Mathf.Max(0.0f, _health - finalDamage);
        EmitSignal(SignalName.DamageTaken, finalDamage, _health);
        if (_health <= 0.0f)
        {
            _isDead = true;
            EmitSignal(SignalName.Died);
        }
    }

    private OperatorStats GetCombatStats()
    {
        _combatStats.MaxHealth = MaxHealth;
        _combatStats.CurrentHealth = _health;
        _combatStats.MentalTraumaResistance = _dnaStats?.MentalTraumaResistance ?? 1.0f;
        _combatStats.QuantumDamageResistance = _dnaStats?.QuantumDamageResistance ?? 0.0f;
        _combatStats.BreachDamageResistance = _dnaStats?.BreachDamageResistance ?? 0.0f;
        _combatStats.IsFractured = _isFractured;
        _combatStats.CriticalChanceWhenFractured =
            _dnaStats?.CriticalChanceWhenFractured ?? 0.0f;
        return _combatStats;
    }

    private static void ValidateMultiplier(float multiplier, string parameterName)
    {
        if (!float.IsFinite(multiplier) || multiplier <= 0.0f)
            throw new ArgumentOutOfRangeException(parameterName);
    }

    private static int GetCraftRank(Dictionary<string, int> inventory, string recipeId)
    {
        if (!inventory.TryGetValue($"craft:{recipeId}", out int rank))
            return 0;
        if (rank < 0)
            throw new InvalidOperationException(
                $"Crafted upgrade rank for '{recipeId}' cannot be negative.");
        return rank;
    }

    private static float GetCraftMultiplier(
        Dictionary<string, int> inventory,
        string recipeId,
        float perRank) =>
        1.0f + GetCraftRank(inventory, recipeId) * perRank;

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

    public bool TryMelee()
    {
        return TryMelee(MeleeDamage * _aegisSlotDamageMultiplier);
    }

    private bool TryMelee(float damage)
    {
        if (_isDead)
            return false;
        if (!float.IsFinite(damage) || damage <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(damage));

        AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerAction(
            this,
            CombatPatternAction.Melee);
        Camera3D? rayCamera = ResolveMeleeRayCamera();
        if (rayCamera is null)
            return false;

        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
            rayCamera.GlobalPosition,
            rayCamera.GlobalPosition + (-rayCamera.GlobalBasis.Z * MeleeRange));
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
        Godot.Collections.Dictionary hit =
            GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (!hit.TryGetValue("collider", out Variant colliderVariant) ||
            colliderVariant.AsGodotObject() is not Node collider)
            return false;

        Node? target = collider;
        while (target is not null)
        {
            if (target is IDamageReceiver receiver)
            {
                receiver.ApplyDamage(damage);
                AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerHit(this, collider);
                GD.Print("[Player] Corte ejecutado.");
                return true;
            }
            target = target.GetParent();
        }
        return false;
    }

    private Camera3D? ResolveMeleeRayCamera()
    {
        Camera3D? rayCamera = _camera;
        if (_cameraMode == CameraMode.Shoulder && _thirdPersonCamera is not null && _thirdPersonCamera.Current)
            rayCamera = _thirdPersonCamera;
        else if (_cameraMode == CameraMode.Isometric && _tacticalCamera is not null && _tacticalCamera.Current)
            rayCamera = _tacticalCamera;
        return rayCamera;
    }

    public bool ToggleLockOn()
    {
        if (_lockOnActive)
        {
            AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerAction(
                this,
                CombatPatternAction.LockOn);
            _lockOnActive = false;
            _lockOnTarget = null;
            _tacticalCamera?.SetLockOnTarget(null);
            NotifyFrontLockOn(false);
            return false;
        }

        Node3D? nearest = null;
        float nearestDistanceSquared = LockOnMaximumRange * LockOnMaximumRange;
        foreach (Node node in GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is not Node3D enemy ||
                !GodotObject.IsInstanceValid(enemy) ||
                !enemy.IsInsideTree())
                continue;
            float distanceSquared = GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition);
            if (distanceSquared < nearestDistanceSquared &&
                HasLineOfSightTo(enemy))
            {
                nearestDistanceSquared = distanceSquared;
                nearest = enemy;
            }
        }

        if (nearest is null)
            return false;
        _lockOnTarget = nearest;
        _lockOnActive = true;
        AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerAction(
            this,
            CombatPatternAction.LockOn);
        _tacticalCamera?.SetLockOnTarget(
            _cameraMode == CameraMode.Isometric ? nearest : null);
        NotifyFrontLockOn(true);
        return true;
    }

    private bool HasLineOfSightTo(Node3D target)
    {
        Camera3D? camera = ResolveMeleeRayCamera();
        Vector3 origin = camera?.GlobalPosition ?? GlobalPosition + Vector3.Up;
        Vector3 targetPosition = target.GlobalPosition;
        PhysicsRayQueryParameters3D query =
            PhysicsRayQueryParameters3D.Create(origin, targetPosition);
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
        Godot.Collections.Dictionary hit =
            GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (!hit.TryGetValue("collider", out Variant colliderVariant) ||
            colliderVariant.AsGodotObject() is not Node hitNode)
        {
            return true;
        }

        return hitNode == target || target.IsAncestorOf(hitNode);
    }

    private void UpdateLockOn(float deltaSeconds)
    {
        if (!_lockOnActive)
            return;
        if (_lockOnTarget is null ||
            !GodotObject.IsInstanceValid(_lockOnTarget) ||
            !_lockOnTarget.IsInsideTree() ||
            GlobalPosition.DistanceSquaredTo(_lockOnTarget.GlobalPosition) >
                LockOnMaximumRange * LockOnMaximumRange)
        {
            _lockOnActive = false;
            _lockOnTarget = null;
            _tacticalCamera?.SetLockOnTarget(null);
            NotifyFrontLockOn(false);
            return;
        }

        Camera3D? camera = ResolveMeleeRayCamera();
        Vector3 origin = camera?.GlobalPosition ?? GlobalPosition + Vector3.Up;
        Vector3 direction = _lockOnTarget.GlobalPosition - origin;
        float horizontalLength = Mathf.Sqrt(
            direction.X * direction.X + direction.Z * direction.Z);
        if (horizontalLength <= 0.0001f)
            return;

        float blend = 1.0f - Mathf.Exp(-LockOnTurnSpeed * deltaSeconds);
        Vector3 playerRotation = GlobalRotation;
        float targetYaw = Mathf.Atan2(-direction.X, -direction.Z);
        playerRotation.Y = Mathf.LerpAngle(playerRotation.Y, targetYaw, blend);
        GlobalRotation = playerRotation;

        if (_cameraPivot is null)
            return;

        float maxPitch = Mathf.DegToRad(MaximumLookAngle);
        float targetPitch = Mathf.Clamp(
            Mathf.Atan2(direction.Y, horizontalLength),
            -maxPitch,
            maxPitch);
        Vector3 pivotRotation = _cameraPivot.Rotation;
        pivotRotation.X = Mathf.LerpAngle(pivotRotation.X, targetPitch, blend);
        _cameraPivot.Rotation = pivotRotation;
        if (_dynamicCamera is not null)
            _dynamicCamera.LookPitch = pivotRotation.X;
    }

    public bool TryPickupObject()
    {
        if (_camera is null || _heldObject is not null)
            return false;

        Vector3 origin = _camera.GlobalPosition;
        Vector3 end = origin + (-_camera.GlobalBasis.Z * ObjectCarryDistance);
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(origin, end);
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
        Godot.Collections.Dictionary hit =
            GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (!hit.TryGetValue("collider", out Variant colliderVariant) ||
            colliderVariant.AsGodotObject() is not RigidBody3D body)
            return false;

        body.Freeze = true;
        body.LinearVelocity = Vector3.Zero;
        body.AngularVelocity = Vector3.Zero;
        _heldObject = body;
        NotifyFrontObjectAction("pickup");
        GD.Print("[Player] Object picked up.");
        return true;
    }

    public bool DropHeldObject()
    {
        if (_heldObject is null)
            return false;
        RigidBody3D body = _heldObject;
        _heldObject = null;
        body.Freeze = false;
        body.LinearVelocity = Vector3.Zero;
        body.AngularVelocity = Vector3.Zero;
        NotifyFrontObjectAction("drop");
        GD.Print("[Player] Object dropped.");
        return true;
    }

    public bool ThrowHeldObject()
    {
        if (_heldObject is null || _camera is null)
            return false;
        RigidBody3D body = _heldObject;
        _heldObject = null;
        body.Freeze = false;
        body.LinearVelocity = Vector3.Zero;
        body.ApplyCentralImpulse(
            -_camera.GlobalBasis.Z * ObjectThrowForce);
        NotifyFrontObjectAction("throw");
        GD.Print("[Player] Object thrown.");
        return true;
    }

    private void NotifyFrontObjectAction(string action)
    {
        Orchestrator.Instance?.RaiseGameEvent(
            new StringName($"player.object.{action}"),
            action);
    }

    private void NotifyFrontLockOn(bool active)
    {
        Orchestrator.Instance?.RaiseGameEvent(
            new StringName("player.lock_on_changed"),
            active);
    }

    public void ApplySymbiosisProfile(float height, float scale)
    {
        if (!float.IsFinite(height) || height <= 0.0f ||
            !float.IsFinite(scale) || scale <= 0.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(height), "Symbiosis dimensions must be finite and positive.");
        }
        _standingCameraHeight = height * 0.8f;
        if (_cameraPivot is not null)
        {
            Vector3 pivotPosition = _cameraPivot.Position;
            pivotPosition.Y = _standingCameraHeight;
            _cameraPivot.Position = pivotPosition;
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        PlayerCombatInputIntent combatIntents = PlayerCombatInputAdapter.Translate(
            @event,
            HarpoonAction,
            HarpoonModeAction,
            ParryAction);

        if (@event.IsActionPressed(ReloadAction) &&
            @event is not InputEventKey { Echo: true })
        {
            _weapon?.TryReload();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (!_isFusedWithAegis &&
            @event.IsActionPressed(MeleeAction) &&
            @event is not InputEventKey { Echo: true })
        {
            TryMelee();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(LockOnAction) &&
            @event is not InputEventKey { Echo: true })
        {
            ToggleLockOn();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("interact") &&
            @event is not InputEventKey { Echo: true })
        {
            if (_heldObject is not null)
                DropHeldObject();
            else
                TryPickupObject();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(ThrowObjectAction) &&
            @event is InputEventMouseButton)
        {
            ThrowHeldObject();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(AegisSyncAction) &&
            @event is not InputEventKey { Echo: true })
        {
            HandleAegisSyncPress();
            GetViewport().SetInputAsHandled();
            return;
        }

        if ((HasPendingAegisSyncTap || _aegisSyncWindowRemaining > 0.0f) &&
            @event.IsActionPressed("pause"))
        {
            CancelPendingAegisSync();
            CancelAegisSyncWindow();
        }

        if (@event.IsActionPressed(TransformAction) &&
            @event is not InputEventKey { Echo: true })
        {
            HandleAegisSlotAction();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_isFusedWithAegis)
        {
            if (@event.IsActionPressed("pause"))
                return;
            if ((combatIntents & PlayerCombatInputIntent.CycleHarpoonMode) != 0)
            {
                CurrentHarpoonMode = (HarpoonMode)(((int)CurrentHarpoonMode + 1) % 3);
                EmitSignal(SignalName.HarpoonModeChanged, (int)CurrentHarpoonMode);
                GD.Print($"[Arpón] Modo: {CurrentHarpoonMode}");
                GetViewport().SetInputAsHandled();
                return;
            }
            if ((combatIntents & PlayerCombatInputIntent.Harpoon) != 0)
            {
                TryFireHarpoon();
                GetViewport().SetInputAsHandled();
                return;
            }
            if ((combatIntents & PlayerCombatInputIntent.Fire) != 0)
                _aegisController?.RequestPilotedWeaponFire(ResolveAegisTargetRoot());
            if ((combatIntents & PlayerCombatInputIntent.Parry) != 0)
                StartParry();
            if (@event is not InputEventMouseMotion)
                GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(MedkitAction) &&
            @event is not InputEventKey { Echo: true })
        {
            UseMedkit();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(ArmorPatchAction) &&
            @event is not InputEventKey { Echo: true })
        {
            UseArmorPatch();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_isUsingMedkit)
        {
            if (@event.IsActionPressed(JumpAction) ||
                @event.IsActionPressed("fire") ||
                @event.IsActionPressed(TransformAction) ||
                @event.IsActionPressed(HarpoonAction) ||
                @event.IsActionPressed(ParryAction))
            {
                GetViewport().SetInputAsHandled();
                return;
            }
        }

        if (@event.IsActionPressed(TransformAction) &&
            @event is not InputEventKey { Echo: true })
        {
            _symbiosisController?.ToggleTransformation();
            GetViewport().SetInputAsHandled();
            return;
        }

        if ((combatIntents & PlayerCombatInputIntent.CycleHarpoonMode) != 0)
        {
            CurrentHarpoonMode = (HarpoonMode)(((int)CurrentHarpoonMode + 1) % 3);
            EmitSignal(SignalName.HarpoonModeChanged, (int)CurrentHarpoonMode);
            GD.Print($"[Arpón] Modo: {CurrentHarpoonMode}");
            GetViewport().SetInputAsHandled();
            return;
        }

        if ((combatIntents & PlayerCombatInputIntent.Harpoon) != 0)
        {
            TryFireHarpoon();
            GetViewport().SetInputAsHandled();
            return;
        }

        if ((combatIntents & PlayerCombatInputIntent.Parry) != 0)
        {
            StartParry();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_mountedElite is not null && @event.IsActionPressed(JumpAction) &&
            @event is not InputEventKey { Echo: true })
        {
            DismountElite();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_mountedElite is not null && @event.IsActionPressed("interact") &&
            @event is not InputEventKey { Echo: true })
        {
            TryPlantClimbCharge();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(TacticalLidarAction) &&
            @event is not InputEventKey { Echo: true })
        {
            SetTacticalLidarActive(!_tacticalLidarActive);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed("spectrum_visor") &&
            @event is not InputEventKey { Echo: true })
        {
            SetSpectrumVisorActive(!_spectrumVisorActive);
            GetViewport().SetInputAsHandled();
            return;
        }

        if (@event.IsActionPressed(JumpAction))
            _inputBuffer?.RegisterPress(_jumpActionName);
        if ((combatIntents & PlayerCombatInputIntent.Fire) != 0)
            _inputBuffer?.RegisterPress("fire");

        if (@event.IsActionPressed(TacticalCameraAction) &&
            @event is not InputEventKey { Echo: true })
        {
            SetCameraMode(_cameraMode == CameraMode.Isometric
                ? CameraMode.FirstPerson
                : CameraMode.Isometric);
            return;
        }

        if (@event.IsActionPressed(CameraCycleAction) &&
            @event is not InputEventKey { Echo: true })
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

        if (@event.IsActionPressed("pause") &&
            @event is not InputEventKey { Echo: true })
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

        float sensitivity = MouseSensitivity * (_userSettings?.Sensitivity ?? 1.0f);
        float invertY = _userSettings?.InvertY == true ? -1.0f : 1.0f;
        RotateY(-mouseMotion.Relative.X * sensitivity);
        if (_cameraPivot is not null)
        {
            Vector3 pivotRotation = _cameraPivot.Rotation;
            float maxPitch = Mathf.DegToRad(MaximumLookAngle);
            pivotRotation.X = Mathf.Clamp(
                pivotRotation.X - mouseMotion.Relative.Y * sensitivity * invertY,
                -maxPitch,
                maxPitch);
            _cameraPivot.Rotation = pivotRotation;
            if (_dynamicCamera is not null)
                _dynamicCamera.LookPitch = pivotRotation.X;
        }
    }

    public override void _Process(double delta)
    {
        // Godot can deliver pending process/physics callbacks after
        // _ExitTree (deferred frames during test/scene teardown): touching
        // native cameras then throws ObjectDisposedException. Bail first.
        if (_teardownStarted)
            return;
        AdvanceAegisSyncWindow(delta);

        if (_camera is not null)
        {
            _camera.HOffset = _cameraBaseHOffset;
            _camera.VOffset = _cameraBaseVOffset;
        }
        if (_thirdPersonCamera is not null)
        {
            _thirdPersonCamera.HOffset = _thirdPersonCameraBaseHOffset;
            _thirdPersonCamera.VOffset = _thirdPersonCameraBaseVOffset;
        }
        if (_tacticalCamera is not null)
        {
            _tacticalCamera.HOffset = _tacticalCameraBaseHOffset;
            _tacticalCamera.VOffset = _tacticalCameraBaseVOffset;
        }

        Camera3D? camera = _cameraMode switch
        {
            CameraMode.FirstPerson => _camera,
            CameraMode.Shoulder => _thirdPersonCamera,
            CameraMode.Isometric => _tacticalCamera,
            _ => null
        };
        if (camera is null)
            return;

        if (_cameraShakeRemaining <= 0.0f)
        {
            _cameraShakeIntensity = 0.0f;
            return;
        }

        float frameDelta = (float)delta;
        _cameraShakeTime += frameDelta;
        _cameraShakeRemaining = Mathf.Max(0.0f, _cameraShakeRemaining - frameDelta);
        float envelope = _cameraShakeDuration > 0.0f
            ? _cameraShakeRemaining / _cameraShakeDuration
            : 0.0f;
        camera.HOffset +=
            Mathf.Sin(_cameraShakeTime * 47.0f) * _cameraShakeIntensity * envelope;
        camera.VOffset +=
            Mathf.Sin(_cameraShakeTime * 61.0f + 0.8f) *
            _cameraShakeIntensity * 0.7f * envelope;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_teardownStarted)
            return;
        if (_isFusedWithAegis)
            return;

        UpdateLockOn((float)delta);

        if (_heldObject is not null)
        {
            if (!GodotObject.IsInstanceValid(_heldObject) ||
                !_heldObject.IsInsideTree())
            {
                _heldObject = null;
            }
            else if (_camera is not null)
            {
                Vector3 carryPosition =
                    _camera.GlobalPosition +
                    (-_camera.GlobalBasis.Z * ObjectCarryDistance) +
                    (Vector3.Up * 0.15f);
                _heldObject.GlobalPosition = carryPosition;
                _heldObject.GlobalRotation = _camera.GlobalRotation;
                _heldObject.LinearVelocity = Vector3.Zero;
                _heldObject.AngularVelocity = Vector3.Zero;
            }
        }

        float deltaSeconds = (float)delta;
        if (_isUsingMedkit)
        {
            _medkitUseRemaining = Mathf.Max(0.0f, _medkitUseRemaining - deltaSeconds);
            int displayedSeconds = Mathf.CeilToInt(_medkitUseRemaining);
            if (displayedSeconds != _lastDisplayedMedkitSeconds)
            {
                _lastDisplayedMedkitSeconds = displayedSeconds;
                RefreshConsumableHud();
            }

            if (_medkitUseRemaining <= 0.0f && !_isCompletingMedkit)
            {
                _isCompletingMedkit = true;
                CompleteMedkitUseAsync();
            }
        }

        if (_armorPatchRemaining > 0.0f)
        {
            _armorPatchRemaining = Mathf.Max(0.0f, _armorPatchRemaining - deltaSeconds);
            int displayedSeconds = Mathf.CeilToInt(_armorPatchRemaining);
            if (displayedSeconds != _lastDisplayedArmorSeconds)
            {
                _lastDisplayedArmorSeconds = displayedSeconds;
                RefreshConsumableHud();
            }
        }

        _harpoonCooldownRemaining = Mathf.Max(0.0f, _harpoonCooldownRemaining - deltaSeconds);
        _parryRecoveryRemaining = Mathf.Max(0.0f, _parryRecoveryRemaining - deltaSeconds);
        if (_isParrying)
        {
            _parryTimer -= deltaSeconds;
            if (_parryTimer <= 0.0f)
            {
                _isParrying = false;
                _parryTimer = 0.0f;
                _parryRecoveryRemaining = 0.25f;
                AIOrchestrator.Instance?.CombatPatterns?.RecordFailedParry(this);
                _combatFeedback?.TriggerFailedParryPenalty(0.25f);
                GD.Print("[Player] Ventana de parry cerrada sin bloqueo.");
            }
        }

        bool buffsExpired = _activeBuffs.AdvanceTime(deltaSeconds);
        _equippedArmor?.AdvanceTime(deltaSeconds);
        if (!ReferenceEquals(_equippedArmor, _equippedHelmet))
            _equippedHelmet?.AdvanceTime(deltaSeconds);
        if (buffsExpired)
        {
            RefreshPermanentHordeUpgrades();
            UpdateDnaVisualInstability(_dnaStats?.VisualInstabilityFactor ?? 0.0f);
        }
        SetCrouching(!_isUsingMedkit && Input.IsActionPressed(CrouchAction));
        UpdateCrouchCamera(deltaSeconds);
        Vector3 velocity = Velocity;
        bool onFloor = IsOnFloor();
        if (_isUsingMedkit)
        {
            velocity.X = 0.0f;
            velocity.Z = 0.0f;
        }

        if (onFloor)
        {
            _coyoteTimeRemaining = Mathf.Max(0.0f, CoyoteTimeSeconds);
        }
        else
        {
            velocity.Y -= _gravity * _hordeGravityMultiplier * deltaSeconds;
            _coyoteTimeRemaining = Mathf.Max(0.0f, _coyoteTimeRemaining - deltaSeconds);
        }

        if (!_isUsingMedkit &&
            _inputBuffer?.WasPressedRecently(_jumpActionName) == true &&
            (onFloor || _coyoteTimeRemaining > 0.0f))
        {
            velocity.Y = JumpVelocity;
            _coyoteTimeRemaining = 0.0f;
            _inputBuffer.Consume(_jumpActionName);
        }

        Vector2 input = _isUsingMedkit
            ? Vector2.Zero
            : Input.GetVector(
                MoveLeftAction,
                MoveRightAction,
                MoveForwardAction,
                MoveBackAction);

        if (!_isUsingMedkit &&
            _camera is not null &&
            _weapon is not null &&
            _inputBuffer?.ConsumeIfPressedRecently("fire") == true)
        {
            if (_mountedElite is not null)
                FireWhileMounted();
            else if (_dualWield is not null)
                _dualWield.FireWeapon(-_camera.GlobalBasis.Z);
            else
                _weapon.Fire(-_camera.GlobalBasis.Z);
        }

        if (_mountedElite is not null && GodotObject.IsInstanceValid(_mountedElite))
        {
            _mountRecoil = Mathf.MoveToward(
                _mountRecoil,
                0.0f,
                MagneticStickForce * deltaSeconds * 0.25f);
            _mountedRecoilOffset = _mountedRecoilOffset.MoveToward(
                Vector3.Zero,
                MagneticStickForce * deltaSeconds);
            float climbInput = Input.GetAxis(MoveBackAction, MoveForwardAction);
            _climbProgress = Mathf.Clamp(
                _climbProgress + climbInput * deltaSeconds * 0.2f,
                0.15f,
                0.9f);
            Vector3 attachedPosition = _mountedElite.GetMountPosition(_climbProgress) +
                _mountedRecoilOffset;
            float magneticBlend = 1.0f - Mathf.Exp(-MagneticStickForce * deltaSeconds);
            GlobalPosition = GlobalPosition.Lerp(attachedPosition, magneticBlend);
            Velocity = Vector3.Zero;
            MoveAndSlide();
            if (_mountRecoil >= MagneticStickForce)
            {
                GD.Print("[Player] Mounted recoil overcame magnetic boot adhesion.");
                DismountElite();
                Velocity = -_camera!.GlobalBasis.Z * MountedShotRecoil;
            }
            return;
        }

        if (input != _previousInput)
        {
            _previousInput = input;
            _synerisAnchor?.PublishInput(InputTag, input.Length(), new Vector3(input.X, 0.0f, input.Y));
        }

        Vector3 direction = GetMovementDirection(input);
        float acceleration = input == Vector2.Zero ? GroundDeceleration : GroundAcceleration;
        float movementSpeed = CurrentMovementSpeed *
            (_symbiosisController?.MovementSpeedMultiplier ?? 1.0f);

        int wallTraversalMode = GetWallTraversalMode(input, onFloor);
        if (wallTraversalMode != WallTraversalModeNone &&
            TryGetWallTraversalVelocity(
                input,
                wallTraversalMode,
                movementSpeed,
                out Vector3 wallVelocity))
        {
            SetWallTraversalMode(wallTraversalMode);
            velocity = wallVelocity;
        }
        else
        {
            SetWallTraversalMode(WallTraversalModeNone);
            velocity.X = Mathf.MoveToward(
                velocity.X, direction.X * movementSpeed, acceleration * deltaSeconds);
            velocity.Z = Mathf.MoveToward(
                velocity.Z, direction.Z * movementSpeed, acceleration * deltaSeconds);
        }

        float landingImpactSpeed = velocity.Y;
        Velocity = velocity;
        MoveAndSlide();
        UpdateFootstepAudio(input, deltaSeconds);
        if (!onFloor && IsOnFloor() && landingImpactSpeed < -1.0f)
        {
            AddCameraShake(Mathf.Clamp(-landingImpactSpeed * 0.025f, 0.04f, 0.16f), 0.22f);
            _inkParticleSystem?.Emit(
                GlobalPosition,
                Vector3.Up,
                10);
        }
        if (!_isInsideBreach &&
            _dnaStats is { PassiveRegenerationPerSecond: > 0.0f } dnaStats)
        {
            Heal(dnaStats.PassiveRegenerationPerSecond *
                 (1.0f + _activeBuffs.PassiveRegenRateBoost) *
                 deltaSeconds);
        }
        if (IsOnFloor())
            _coyoteTimeRemaining = Mathf.Max(0.0f, CoyoteTimeSeconds);
    }

    public void EnterAegisFusion(AegisController aegis)
    {
        ArgumentNullException.ThrowIfNull(aegis);
        if (!GodotObject.IsInstanceValid(aegis) || !aegis.IsInsideTree() ||
            (_aegisController is not null && _aegisController != aegis))
        {
            throw new InvalidOperationException("The pilot cannot fuse with this A.E.G.I.S. entity.");
        }

        TrackAegisController(aegis);
        SetWallTraversalMode(WallTraversalModeNone);
        _isFusedWithAegis = true;
        Velocity = Vector3.Zero;
        if (_collisionShape is not null)
            _collisionShape.Disabled = true;
        if (_playerVisual is not null)
            _playerVisual.Visible = false;
        _mutationVisual?.SetThirdPersonVisible(false);
        if (_symbiosisVisual is not null)
            _symbiosisVisual.Visible = false;
        if (_camera is not null)
            _camera.Current = false;
        _combatFeedback?.SetCameraAnchor(aegis.FeedbackCamera);
        if (_thirdPersonCamera is not null)
            _thirdPersonCamera.Current = false;
        if (_tacticalCamera is not null)
            _tacticalCamera.Current = false;
        SetPhysicsProcess(false);
    }

    internal bool CycleFusedAegisPreset(AegisController aegis)
    {
        if (!_isFusedWithAegis ||
            _aegisController != aegis ||
            !GodotObject.IsInstanceValid(aegis))
        {
            return false;
        }

        SymbiosisController symbiosisController = _symbiosisController
            ?? throw new InvalidOperationException("The fused pilot has no SymbiosisController.");
        return symbiosisController.CycleAegisPreset();
    }

    public void ExitAegisFusion(AegisController aegis, Vector3 position, Basis basis)
    {
        if (!_isFusedWithAegis || _aegisController != aegis)
            return;

        GlobalPosition = position + basis.Z * 2.2f + Vector3.Up * 0.2f;
        GlobalRotation = new Vector3(GlobalRotation.X, aegis.GlobalRotation.Y, GlobalRotation.Z);
        Velocity = Vector3.Zero;
        _isFusedWithAegis = false;
        TrackAegisController(aegis);
        if (_collisionShape is not null)
            _collisionShape.Disabled = false;
        _mutationVisual?.SetThirdPersonVisible(_cameraMode != CameraMode.FirstPerson);
        if (_symbiosisVisual is not null && _symbiosisController is not null)
            _symbiosisVisual.Visible =
                _symbiosisController.CurrentState != FormState.PilotHuman;
        SetPhysicsProcess(true);
        SetCameraMode(_cameraMode);
    }

    public void OnAegisRemoved(AegisController aegis)
    {
        if (_aegisController != aegis)
            return;

        CancelPendingAegisSync();
        if (_isFusedWithAegis)
            ExitAegisFusion(aegis, aegis.GlobalPosition, aegis.GlobalBasis);
        if (GodotObject.IsInstanceValid(aegis))
        {
            aegis.HpDepleted -= OnAegisUnavailable;
            aegis.RampageStarted -= OnAegisUnavailable;
        }
        _aegisController = null;
    }

    internal bool HasPendingAegisSyncTap => _aegisSyncTapTimeRemaining >= 0.0f;

    public void PublishAegisHudState()
    {
        EmitAegisSlotChanged();
        EmitSignal(SignalName.AegisSyncWindowChanged, _aegisSyncWindowRemaining > 0.0f);
    }

    private void HandleAegisSlotAction()
    {
        if (_isDead || _teardownStarted)
            return;

        AegisSyncSettings settings = AegisSyncSlotCatalog.Settings;
        if (_aegisSyncWindowRemaining > 0.0f)
        {
            bool timingHit =
                !_aegisSyncStrikeConsumed &&
                _aegisSyncCooldownRemaining <= 0.0f &&
                IsAegisSyncPerfectWindow &&
                IsCombatEncounterActive();
            _aegisSyncStrikeConsumed = true;
            CancelAegisSyncWindow();
            _aegisSyncCooldownRemaining = settings.AssistCooldownSeconds;
            _aegisSlotCycleCooldownRemaining = Mathf.Max(
                _aegisSlotCycleCooldownRemaining,
                settings.AssistCooldownSeconds);

            if (timingHit && TryPerformAegisEntryStrike(settings))
            {
                _combatFeedback?.TriggerHitPulse(0.85f);
                _combatFeedback?.TriggerParryMicroHitstop(
                    settings.AssistHitstopSeconds,
                    Vector3.Back,
                    0.35f);
            }
            return;
        }

        if (_aegisSyncCooldownRemaining > 0.0f ||
            _aegisSlotCycleCooldownRemaining > 0.0f)
        {
            return;
        }

        Node3D targetRoot = ResolveAegisTargetRoot();
        AegisController? companion = targetRoot as AegisController;
        int currentSlot = companion?.CurrentSyncSlotIndex ??
            _symbiosisController?.AegisSlotIndex ?? -1;
        int nextSlotIndex = (currentSlot + 1) % 3;
        AegisSyncSlotDefinition slot = AegisSyncSlotCatalog.GetSlot(nextSlotIndex);
        if (companion is not null)
        {
            companion.ApplySyncSlot(slot);
            if (companion.IsPiloted)
                _symbiosisController?.ApplyAegisSyncSlot(slot);
        }
        else
        {
            SymbiosisController symbiosis = _symbiosisController
                ?? throw new InvalidOperationException("The player has no SymbiosisController.");
            symbiosis.ApplyAegisSyncSlot(slot);
        }

        _aegisSlotCycleCooldownRemaining = settings.SlotCycleCooldownSeconds;
        EmitAegisSlotChanged();
        _combatFeedback?.TriggerHitPulse(0.6f);

        if (IsCombatEncounterActive())
        {
            _aegisSyncWindowRemaining = settings.WindowSeconds;
            _aegisSyncStrikeConsumed = false;
            EmitSignal(SignalName.AegisSyncWindowChanged, true);
        }
    }

    private bool TryPerformAegisEntryStrike(AegisSyncSettings settings)
    {
        Node3D targetRoot = ResolveAegisTargetRoot();
        AegisController? companion = targetRoot as AegisController;
        return companion is not null
            ? companion.TryEntryStrikeAssist(settings.AssistDamage, settings.AssistRangeMeters)
            : TryMelee(settings.AssistDamage * _aegisSlotDamageMultiplier);
    }

    private Node3D ResolveAegisTargetRoot() =>
        GetUsableAegisCompanion() is { } companion
            ? companion
            : this;

    internal Node3D ResolveAegisTargetRootForFire() => ResolveAegisTargetRoot();

    private AegisController? GetUsableAegisCompanion()
    {
        AegisController? companion = GetValidAegisController();
        return companion is not null && !companion.IsRampage && !companion.IsDefeated
            ? companion
            : null;
    }

    private bool IsCombatEncounterActive()
    {
        foreach (Node node in GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is Node3D enemy &&
                GodotObject.IsInstanceValid(enemy) &&
                enemy.IsInsideTree())
            {
                return true;
            }
        }

        return false;
    }

    private void EmitAegisSlotChanged()
    {
        AegisController? companion = GetUsableAegisCompanion();
        if (companion is not null)
        {
            int slotIndex = companion.CurrentSyncSlotIndex;
            string label = slotIndex >= 0
                ? companion.CurrentSyncSlotName
                : "AEGIS";
            EmitSignal(SignalName.AegisSlotChanged, slotIndex, label, true);
            return;
        }

        int playerSlotIndex = _symbiosisController?.AegisSlotIndex ?? -1;
        string playerLabel = playerSlotIndex >= 0
            ? AegisSyncSlotCatalog.GetSlot(playerSlotIndex).Label
            : "Piloto";
        EmitSignal(SignalName.AegisSlotChanged, playerSlotIndex, playerLabel, false);
    }

    private void CancelAegisSyncWindow()
    {
        if (_aegisSyncWindowRemaining <= 0.0f)
            return;

        _aegisSyncWindowRemaining = 0.0f;
        EmitSignal(SignalName.AegisSyncWindowChanged, false);
    }

    private void HandleAegisSyncPress()
    {
        if (IsAegisUnavailable())
        {
            CancelPendingAegisSync();
            GD.PushWarning("[A.E.G.I.S.] Sync is unavailable while the frame is rampaging or defeated.");
            return;
        }

        if (HasPendingAegisSyncTap)
        {
            CancelPendingAegisSync();
            ExecuteDirectAegisLink();
            return;
        }

        _aegisSyncTapTimeRemaining = AegisSyncDoubleTapWindowSeconds;
    }

    internal void AdvanceAegisSyncWindow(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0.0 || delta > float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(delta));
        float step = (float)delta;
        _aegisSyncCooldownRemaining = Mathf.Max(0.0f, _aegisSyncCooldownRemaining - step);
        _aegisSlotCycleCooldownRemaining = Mathf.Max(
            0.0f,
            _aegisSlotCycleCooldownRemaining - step);

        if (_aegisSyncWindowRemaining > 0.0f)
        {
            _aegisSyncWindowRemaining = Mathf.Max(0.0f, _aegisSyncWindowRemaining - step);
            if (_aegisSyncWindowRemaining <= 0.0f)
            {
                _aegisSyncStrikeConsumed = true;
                _aegisSyncCooldownRemaining = AegisSyncSlotCatalog.Settings.AssistCooldownSeconds;
                EmitSignal(SignalName.AegisSyncWindowChanged, false);
            }
        }

        if (!HasPendingAegisSyncTap)
            return;
        if (IsAegisUnavailable())
        {
            CancelPendingAegisSync();
            return;
        }

        if (delta >= _aegisSyncTapTimeRemaining)
        {
            CancelPendingAegisSync();
            ExecuteAegisCallOrRegroup();
            return;
        }

        _aegisSyncTapTimeRemaining -= delta;
    }

    public void CancelPendingAegisSync()
    {
        _aegisSyncTapTimeRemaining = NoPendingAegisSyncTap;
        CancelAegisSyncWindow();
        _aegisSyncStrikeConsumed = true;
    }

    private void ExecuteAegisCallOrRegroup()
    {
        if (IsAegisUnavailable())
        {
            GD.PushWarning("[A.E.G.I.S.] Cannot call or regroup while the frame is rampaging or defeated.");
            return;
        }

        AegisController? aegis = GetValidAegisController();
        if (aegis is null)
        {
            DeployAegis();
            return;
        }

        aegis.CommandRegroup();
        GD.Print("[A.E.G.I.S.] Core gambit: regroup.");
    }

    private void ExecuteDirectAegisLink()
    {
        if (IsAegisUnavailable())
        {
            GD.PushWarning("[A.E.G.I.S.] Fusion is unavailable while the frame is rampaging or defeated.");
            return;
        }

        AegisController? aegis = GetValidAegisController();
        if (aegis is null)
        {
            GD.PushWarning("[A.E.G.I.S.] Double-tap fusion requires a deployed frame; single-tap to call it.");
            return;
        }

        bool succeeded = _isFusedWithAegis
            ? aegis.TryUnfusePilot()
            : aegis.TryFusePilot(this);
        if (!succeeded)
        {
            GD.PushWarning(
                "[A.E.G.I.S.] Fusion is unavailable: check range, pilot assignment, and frame state.");
        }
    }

    private bool IsAegisUnavailable()
    {
        AegisController? aegis = GetValidAegisController();
        return aegis is not null && (aegis.IsRampage || aegis.IsDefeated);
    }

    private AegisController? GetValidAegisController()
    {
        AegisController? aegis = _aegisController;
        return aegis is not null && GodotObject.IsInstanceValid(aegis) ? aegis : null;
    }

    private void TrackAegisController(AegisController aegis)
    {
        if (_aegisController == aegis)
            return;

        if (_aegisController is not null && GodotObject.IsInstanceValid(_aegisController))
        {
            _aegisController.HpDepleted -= OnAegisUnavailable;
            _aegisController.RampageStarted -= OnAegisUnavailable;
        }

        _aegisController = aegis;
        aegis.HpDepleted += OnAegisUnavailable;
        aegis.RampageStarted += OnAegisUnavailable;
        if (aegis.IsRampage || aegis.IsDefeated)
            CancelPendingAegisSync();
    }

    private void OnAegisUnavailable()
    {
        CancelPendingAegisSync();
    }

    private void DeployAegis()
    {
        PackedScene scene = AegisScene
            ?? throw new InvalidOperationException(
                $"{nameof(AegisScene)} must be assigned in Player.tscn before deployment.");
        Node parent = GetParent()
            ?? throw new InvalidOperationException("The pilot must have a scene parent to deploy A.E.G.I.S.");
        Node instance = scene.Instantiate();
        if (instance is not AegisController aegis)
        {
            instance.Free();
            throw new InvalidOperationException($"{nameof(AegisScene)} must instantiate an AegisController.");
        }

        aegis.Name = $"Aegis_{GetInstanceId()}";
        parent.AddChild(aegis);
        aegis.GlobalTransform = GlobalTransform;
        aegis.GlobalPosition += GlobalBasis.X * 2.8f;
        aegis.SetPilot(this);
        TrackAegisController(aegis);
        GD.Print("[A.E.G.I.S.] Deployed as an independent companion. Press Z nearby to fuse.");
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
        _combatFeedback?.SetCameraAnchor(camera);
        if (_tacticalCamera is not null)
        {
            _tacticalCamera.SetLockOnTarget(
                mode == CameraMode.Isometric && _lockOnActive
                    ? _lockOnTarget
                    : null);
        }
        _mutationVisual?.SetThirdPersonVisible(mode != CameraMode.FirstPerson);
        if (_playerVisual is not null)
            _playerVisual.Visible = mode != CameraMode.FirstPerson;
        if (_symbiosisVisual is not null)
        {
            bool formActive = _symbiosisController is not null &&
                _symbiosisController.CurrentState != FormState.PilotHuman;
            _symbiosisVisual.Visible = mode != CameraMode.FirstPerson && formActive;
        }
    }

    private void UpdateFootstepAudio(Vector2 input, float deltaSeconds)
    {
        if (_footstepSfx is null || !IsOnFloor() || input.LengthSquared() <= 0.01f)
        {
            _footstepTimer = 0.0f;
            return;
        }

        float horizontalSpeed = new Vector2(Velocity.X, Velocity.Z).Length();
        if (horizontalSpeed < 0.2f)
            return;

        _footstepTimer -= deltaSeconds;
        if (_footstepTimer > 0.0f)
            return;

        _footstepSfx.PlayRandom();
        _footstepTimer = Mathf.Lerp(
            0.55f,
            0.34f,
            Mathf.Clamp(horizontalSpeed / Mathf.Max(MoveSpeed, 0.1f), 0.0f, 1.0f));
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

    private void TryFireHarpoon()
    {
        if (_isDead || _harpoonCooldownRemaining > 0.0f || _camera is null)
            return;

        AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerAction(
            this,
            CombatPatternAction.Harpoon);
        _harpoonCooldownRemaining = HarpoonCooldownSeconds;
        Vector3 origin = _camera.GlobalPosition;
        Vector3 direction = -_camera.GlobalBasis.Z;
        if (CurrentHarpoonMode == HarpoonMode.Escape)
        {
            FireHarpoonEscape(origin, direction);
            return;
        }

        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
            origin,
            origin + direction * HarpoonRange);
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
        query.CollideWithAreas = true;
        Godot.Collections.Dictionary hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (!hit.TryGetValue("collider", out Variant colliderVariant) ||
            colliderVariant.AsGodotObject() is not Node hitNode)
        {
            GD.Print("[Symbiosis] Harpoon missed.");
            return;
        }

        if (CurrentHarpoonMode == HarpoonMode.Attract)
        {
            EnemyController? enemy = FindEnemyController(hitNode);
            if (enemy is null)
            {
                GD.Print("[Arpón] Atraer requiere apuntar a un enemigo.");
                return;
            }

            Vector3 pullDirection = GlobalPosition - enemy.GlobalPosition;
            pullDirection.Y *= 0.35f;
            if (pullDirection.LengthSquared() > 0.000001f)
            {
                enemy.ApplyImpulse(pullDirection.Normalized() * HarpoonAttractForce);
                GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem")?.Emit(
                    enemy.GlobalPosition,
                    pullDirection,
                    18,
                    prioritize: true);
            }
            _symbiosisController?.OnHarpoonHit(enemy.GlobalPosition);
            GD.Print("[Arpón] Enemigo atraído.");
            return;
        }

        IDamageReceiver? receiver = null;
        Node? target = hitNode;
        while (target is not null)
        {
            if (target is IDamageReceiver damageReceiver &&
                (target.IsInGroup("Enemies") || target is EliteColossusWeakPoint))
            {
                receiver = damageReceiver;
                break;
            }

            target = target.GetParent();
        }

        if (receiver is null)
        {
            GD.Print("[Symbiosis] Harpoon impact did not hit a damageable enemy.");
            return;
        }

        receiver.ApplyDamage(HarpoonDamage);
        AIOrchestrator.Instance?.CombatPatterns?.RecordPlayerHit(this, hitNode);
        Vector3 impactPosition = hit["position"].AsVector3();
        _symbiosisController?.OnHarpoonHit(impactPosition);

        EliteColossus? elite = FindEliteColossus(hitNode);
        if (elite is not null)
            TryMountElite(elite);
    }

    private void FireHarpoonEscape(Vector3 origin, Vector3 direction)
    {
        DismountElite();
        Vector3 escapeDirection = direction.Normalized();
        escapeDirection.Y = Mathf.Max(0.35f, escapeDirection.Y);
        escapeDirection = escapeDirection.Normalized();
        Velocity += escapeDirection * HarpoonEscapeForce;
        GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem")?.Emit(
            GlobalPosition,
            escapeDirection,
            24,
            prioritize: true);
        _symbiosisController?.OnHarpoonHit(origin + escapeDirection);
        GD.Print("[Arpón] Escape ejecutado.");
    }

    private static EnemyController? FindEnemyController(Node? node)
    {
        while (node is not null)
        {
            if (node is EnemyController enemy)
                return enemy;
            node = node.GetParent();
        }

        return null;
    }

    public bool TryMountElite(Node3D elite)
    {
        if (!HasMagneticBoots || elite is not EliteColossus colossus || _isDead ||
            (_mountedElite is not null && GodotObject.IsInstanceValid(_mountedElite)))
        {
            return false;
        }

        MountElite(colossus);
        return true;
    }

    public void MountElite(Node3D elite)
    {
        if (!HasMagneticBoots)
            throw new InvalidOperationException("The player does not have magnetic boots.");
        if (elite is not EliteColossus colossus)
            throw new ArgumentException("Only an Elite Colossus can be mounted.", nameof(elite));
        if (_isDead || (_mountedElite is not null && GodotObject.IsInstanceValid(_mountedElite)))
            throw new InvalidOperationException("The player cannot mount another Elite Colossus.");

        colossus.OnPilotMount(this);
        SetWallTraversalMode(WallTraversalModeNone);
        _mountedElite = colossus;
        _hitTriggerCharge = 0;
        _climbProgress = 0.3f;
        _mountRecoil = 0.0f;
        _mountedRecoilOffset = Vector3.Zero;
        GlobalPosition = colossus.GetMountPosition(_climbProgress);
        GD.Print("[Player] Magnetic boots engaged; attached to the Elite Colossus.");
    }

    public void FireWhileMounted()
    {
        if (_mountedElite is null || !GodotObject.IsInstanceValid(_mountedElite) ||
            _camera is null || _weapon is null)
        {
            return;
        }

        Vector3 direction = -_camera.GlobalBasis.Z;
        _weapon.Fire(direction);
        _hitTriggerCharge += 0.5f;
        _mountRecoil += MountedShotRecoil;
        _mountedRecoilOffset += _camera.GlobalBasis.Z * (MountedShotRecoil * 0.2f);
        GD.Print("[Player] Mounted shot fired; recoil is loading against magnetic adhesion.");

        if (_hitTriggerCharge < HitTriggerHitsRequired)
            return;

        _hitTriggerCharge = 0.0f;
        float criticalDamage = _weapon.Damage * HitTriggerDamageMultiplier;
        _mountedElite.ApplyMountedCriticalDamage(criticalDamage);
        _symbiosisController?.OnHarpoonHit(_mountedElite.WeakPoint?.GlobalPosition ??
            _mountedElite.GlobalPosition);
        GD.Print($"[Player] HIT TRIGGER released for {criticalDamage:0.#} critical damage.");
    }

    public void OnEliteShakenOff(EliteColossus elite)
    {
        if (_mountedElite != elite)
            return;

        GD.Print("[Player] The Colossus shook the pilot off.");
        DismountElite();
        Velocity = Vector3.Up * JumpVelocity;
    }

    private void TryPlantClimbCharge()
    {
        if (_mountedElite is null || !GodotObject.IsInstanceValid(_mountedElite))
            return;

        float chargeDamage = (_weapon?.Damage ?? 0.0f) * HitTriggerDamageMultiplier;
        if (chargeDamage <= 0.0f)
        {
            GD.PushWarning("[Player] Cannot plant a climb charge without an active weapon.");
            return;
        }

        if (!_mountedElite.PlantClimbCharge(chargeDamage))
            GD.Print("[Player] A climb charge is already armed.");
    }

    public void DismountElite()
    {
        EliteColossus? elite = _mountedElite;
        _mountedElite = null;
        _hitTriggerCharge = 0;
        _mountRecoil = 0.0f;
        _mountedRecoilOffset = Vector3.Zero;
        if (elite is not null && GodotObject.IsInstanceValid(elite))
        {
            elite.OnPilotDismount(this);
            GlobalPosition += Vector3.Up * 1.5f;
            GD.Print("[Player] Magnetic boots disengaged; dismounting.");
        }
    }

    private static EliteColossus? FindEliteColossus(Node? node)
    {
        while (node is not null)
        {
            if (node is EliteColossus elite)
                return elite;
            node = node.GetParent();
        }

        return null;
    }

    private HordeLootAndScoringSystem? FindHordeLootSystem()
    {
        Node? node = GetTree().GetFirstNodeInGroup(HordeLootAndScoringSystem.HordeGroupName);
        return node is HordeLootAndScoringSystem lootSystem &&
               GodotObject.IsInstanceValid(lootSystem)
            ? lootSystem
            : null;
    }

    private bool CanStandUp()
    {
        if (_capsuleShape is null ||
            _collisionShape is null ||
            _standUpShape is null ||
            _standUpQuery is null ||
            GetWorld3D() is not { } world)
            return false;

        _standUpShape.Height = StandHeight;
        Transform3D standTransform = _collisionShape.GlobalTransform;
        standTransform.Origin += _collisionShape.GlobalBasis.Y *
            (StandHeight - _capsuleShape.Height) * 0.5f;
        _standUpQuery.Shape = _standUpShape;
        _standUpQuery.Transform = standTransform;
        _standUpQuery.CollisionMask = CollisionMask;
        return world.DirectSpaceState.IntersectShape(_standUpQuery, 1).Count == 0;
    }

    private void UpdateCrouchCamera(float deltaSeconds)
    {
        if (_cameraPivot is null)
            return;

        Vector3 cameraPosition = _cameraPivot.Position;
        float targetHeight = _isCrouching ? CrouchCameraHeight : _standingCameraHeight;
        cameraPosition.Y = Mathf.MoveToward(cameraPosition.Y, targetHeight, 4.0f * deltaSeconds);
        _cameraPivot.Position = cameraPosition;

        float baseFov = _userSettings?.Fov ?? 75.0f;
        float targetFov = _isCrouching ? Mathf.Max(20.0f, baseFov - 5.0f) : baseFov;
        if (_camera is not null)
            _camera.Fov = Mathf.MoveToward(_camera.Fov, targetFov, 20.0f * deltaSeconds);
        if (_thirdPersonCamera is not null)
            _thirdPersonCamera.Fov = Mathf.MoveToward(_thirdPersonCamera.Fov, targetFov, 20.0f * deltaSeconds);
    }
}
