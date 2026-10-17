using System;
using Godot;
using ConquerOfDarkness;
using ConquerOfDarkness.Data;
using ConquerOfDarkness.Equipment;
using Sinerys.Systems;
using Sinerys.Vision.Core;
using ConquerOfDarkness.Physics;

namespace Sinerys.Combat;

[GlobalClass]
public partial class AegisController : CharacterBody3D, ConquerOfDarkness.IDamageReceiver
{
    private const string GravitySetting = "physics/3d/default_gravity";
    private const float RampageDurationSeconds = 10.0f;
    private const float EnemyRefreshIntervalSeconds = 0.25f;

    [Signal]
    public delegate void HpDepletedEventHandler();

    [Signal]
    public delegate void RampageStartedEventHandler();

    [Signal]
    public delegate void PilotEjectedEventHandler();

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

    private MeshInstance3D _bodyMesh = null!;
    private ShaderMaterial _rampageMaterial = null!;
    private AegisCoreSystem? _coreSystem;
    private AegisCustomizationManager? _customizationManager;
    private AegisUnleashedSystem? _unleashed;
    private HydrodynamicMovementSystem? _hydrodynamics;
    private AntimatterEngineSystem? _antimatterEngine;
    private MHDShieldSystem? _mhdShield;
    private ZeroPointEnergySystem? _zeroPointEnergy;
    private InputManager? _inputManager;
    private Node3D? _nearestEnemy;
    private float _gravity;
    private float _rampageTimeRemaining;
    private float _enemyRefreshRemaining;
    private bool _isRampage;
    private bool _isDefeated;
    private const float MaximumEnergy = 1000.0f;

    [Export]
    public NodePath HydrodynamicSystemPath { get; set; } = new("HydrodynamicMovementSystem");

    [Export]
    public NodePath AntimatterEnginePath { get; set; } = new("AntimatterEngineSystem");

    [Export]
    public NodePath MhdShieldPath { get; set; } = new("MHDShieldSystem");

    [Export]
    public NodePath ZeroPointEnergyPath { get; set; } = new("ZeroPointEnergySystem");

    public bool IsRampage => _isRampage;
    public bool IsRampageActive => _isRampage;

    public override void _Ready()
    {
        if (!float.IsFinite(MaxHp) || MaxHp <= 0.0f)
            throw new InvalidOperationException($"{nameof(MaxHp)} must be a finite positive value.");
        if (!float.IsFinite(CurrentHp) || !float.IsFinite(Energy) ||
            Energy < 0.0f || Energy > MaximumEnergy)
            throw new InvalidOperationException(
                $"A.E.G.I.S. energy must be finite and between 0 and {MaximumEnergy}.");
        if (!float.IsFinite(Speed) || Speed < 0.0f ||
            !float.IsFinite(RampageSpeed) || RampageSpeed < 0.0f)
        {
            throw new InvalidOperationException("A.E.G.I.S. movement speeds must be finite and non-negative.");
        }

        CurrentHp = Mathf.Clamp(CurrentHp, 0.0f, MaxHp);
        _gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        _bodyMesh = GetNodeOrNull<MeshInstance3D>(VisualPath)
            ?? throw new InvalidOperationException(
                $"{nameof(AegisController)} requires a MeshInstance3D at '{VisualPath}'.");
        _rampageMaterial = _bodyMesh.MaterialOverride as ShaderMaterial
            ?? throw new InvalidOperationException(
                $"{nameof(AegisController)} requires a ShaderMaterial on '{VisualPath}'.");

        _coreSystem = GetNodeOrNull<AegisCoreSystem>("AegisCoreSystem");
        if (_coreSystem is null)
        {
            _coreSystem = new AegisCoreSystem { Name = "AegisCoreSystem" };
            AddChild(_coreSystem);
        }

        _customizationManager = GetNodeOrNull<AegisCustomizationManager>("AegisCustomizationManager");
        if (_customizationManager is null)
        {
            _customizationManager = new AegisCustomizationManager { Name = "AegisCustomizationManager" };
            AddChild(_customizationManager);
        }

        _unleashed = GetNodeOrNull<AegisUnleashedSystem>("AegisUnleashedSystem");
        if (_unleashed is null)
        {
            _unleashed = new AegisUnleashedSystem { Name = "AegisUnleashedSystem" };
            AddChild(_unleashed);
        }

        _hydrodynamics = GetNodeOrNull<HydrodynamicMovementSystem>(HydrodynamicSystemPath);
        if (_hydrodynamics is null)
        {
            _hydrodynamics = new HydrodynamicMovementSystem
            {
                Name = "HydrodynamicMovementSystem"
            };
            AddChild(_hydrodynamics);
        }

        _antimatterEngine = GetNodeOrNull<AntimatterEngineSystem>(AntimatterEnginePath);
        if (_antimatterEngine is null)
        {
            _antimatterEngine = new AntimatterEngineSystem { Name = "AntimatterEngineSystem" };
            AddChild(_antimatterEngine);
        }

        _mhdShield = GetNodeOrNull<MHDShieldSystem>(MhdShieldPath);
        if (_mhdShield is null)
        {
            _mhdShield = new MHDShieldSystem { Name = "MHDShieldSystem" };
            AddChild(_mhdShield);
        }

        _zeroPointEnergy = GetNodeOrNull<ZeroPointEnergySystem>(ZeroPointEnergyPath);
        if (_zeroPointEnergy is null)
        {
            _zeroPointEnergy = new ZeroPointEnergySystem { Name = "ZeroPointEnergySystem" };
            AddChild(_zeroPointEnergy);
        }

        _inputManager = GetNodeOrNull<InputManager>("/root/InputManager");
        if (_inputManager is not null)
            _inputManager.AegisUnleashedRequested += OnAegisUnleashedRequested;

        AddToGroup("Aegis");
    }

    public override void _ExitTree()
    {
        if (_inputManager is not null && GodotObject.IsInstanceValid(_inputManager))
            _inputManager.AegisUnleashedRequested -= OnAegisUnleashedRequested;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = Mathf.Max(0.0f, (float)delta);
        Vector3 currentVelocity = Velocity;
        if (!IsOnFloor())
            currentVelocity.Y -= _gravity * dt;
        else if (currentVelocity.Y < 0.0f)
            currentVelocity.Y = 0.0f;

        Vector3 direction = _isRampage ? GetNearestEnemyDirection(dt) : Vector3.Zero;
        float moveSpeed = (_isRampage ? RampageSpeed : Speed) *
            (_coreSystem?.CurrentProfile.MobilityMultiplier ?? 1.0f) *
            (_unleashed?.MovementMultiplier ?? 1.0f);
        Vector3 desiredHorizontalVelocity = direction * moveSpeed;
        if (_hydrodynamics is { MediumDensity: > 0.0f })
        {
            Vector3 horizontalVelocity = new(currentVelocity.X, 0.0f, currentVelocity.Z);
            Vector3 nextHorizontalVelocity = _hydrodynamics.MoveTowardVelocity(
                horizontalVelocity,
                desiredHorizontalVelocity,
                dt);
            currentVelocity.X = nextHorizontalVelocity.X;
            currentVelocity.Z = nextHorizontalVelocity.Z;
        }
        else
        {
            currentVelocity.X = desiredHorizontalVelocity.X;
            currentVelocity.Z = desiredHorizontalVelocity.Z;
        }

        Velocity = currentVelocity;
        MoveAndSlide();

        if (!_isDefeated && !_isRampage && _zeroPointEnergy is { IsEnabled: true })
        {
            Energy = Mathf.Min(
                MaximumEnergy,
                Energy + _zeroPointEnergy.GenerateEnergy(dt, MaximumEnergy - Energy));
        }

        if (_isRampage)
        {
            _rampageTimeRemaining -= dt;
            if (_rampageTimeRemaining <= 0.0f)
                EjectPilot();
        }
    }

    public void ApplyDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
        if (_isRampage || _isDefeated || amount == 0.0f)
            return;

        float defenseMultiplier = _coreSystem?.CurrentProfile.DefenseMultiplier ?? 1.0f;
        float adjustedDamage = amount *
            (_unleashed?.IncomingDamageMultiplier ?? 1.0f) /
            defenseMultiplier;
        if (_mhdShield is not null &&
            _mhdShield.TryAbsorb(
                adjustedDamage,
                Energy,
                out float remainingDamage,
                out float energyConsumed))
        {
            Energy = Mathf.Max(0.0f, Energy - energyConsumed);
            adjustedDamage = remainingDamage;
        }

        CurrentHp = Mathf.Max(0.0f, CurrentHp - adjustedDamage);
        if (CurrentHp <= 0.0f)
        {
            _isDefeated = true;
            EmitSignal(SignalName.HpDepleted);
            TriggerRampageProtocol();
        }
    }

    public void TriggerRampageProtocol()
    {
        if (_isRampage)
            return;

        if (_unleashed?.IsActive == true)
            _unleashed.Cancel();

        _isRampage = true;
        _rampageTimeRemaining = RampageDurationSeconds;
        _rampageMaterial.SetShaderParameter("palette_mode", 1);
        EmitSignal(SignalName.RampageStarted);
    }

    public bool TrySelectUnleashedMode(AegisUnleashedMode mode) =>
        (_unleashed ?? throw new InvalidOperationException("A.E.G.I.S. Unleashed is not initialized."))
            .TrySelectMode(mode);

    public bool TrySelectAegisSet(AegisArchetype archetype)
    {
        AegisCoreSystem core =
            _coreSystem ?? throw new InvalidOperationException("A.E.G.I.S. Core is not initialized.");
        AegisCustomizationManager customization =
            _customizationManager ?? throw new InvalidOperationException("A.E.G.I.S. customization is not initialized.");
        if (!customization.TrySelectSet(archetype))
            return false;

        if (!core.TrySetArchetype(archetype))
            throw new InvalidOperationException($"A.E.G.I.S. Core rejected catalog archetype '{archetype}'.");
        return true;
    }

    public void LoadAegisProgress(PlayerProgressData progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        (_customizationManager ??
            throw new InvalidOperationException("A.E.G.I.S. customization is not initialized."))
            .LoadProgress(progress);
        (_coreSystem ?? throw new InvalidOperationException("A.E.G.I.S. Core is not initialized."))
            .LoadProgress(progress);
    }

    public void SaveAegisProgress(PlayerProgressData progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        (_coreSystem ?? throw new InvalidOperationException("A.E.G.I.S. Core is not initialized."))
            .SaveProgress(progress);
        (_customizationManager ??
            throw new InvalidOperationException("A.E.G.I.S. customization is not initialized."))
            .SaveProgress(progress);
        progress.Validate();
    }

    public bool TryActivateUnleashed(AegisUnleashedMode mode, bool inCombat)
    {
        AegisUnleashedSystem unleashed =
            _unleashed ?? throw new InvalidOperationException("A.E.G.I.S. Unleashed is not initialized.");
        if (_isDefeated || Energy < unleashed.ActivationEnergyCost)
            return false;
        if (!unleashed.TryActivate(mode, inCombat))
            return false;

        Energy -= unleashed.ActivationEnergyCost;
        return true;
    }

    public bool TryActivateMhdShield() =>
        !_isDefeated && !_isRampage && Energy > 0.0f && (_mhdShield ??
            throw new InvalidOperationException("A.E.G.I.S. MHD shield is not initialized."))
            .TryActivate();

    public void DeactivateMhdShield() =>
        (_mhdShield ??
            throw new InvalidOperationException("A.E.G.I.S. MHD shield is not initialized."))
            .Deactivate();

    public float RefuelAntimatter(float requestedGrams)
    {
        if (P2PNetworkManager.Instance is { IsNetworkActive: true, IsHost: false })
            return 0.0f;

        AntimatterEngineSystem engine = _antimatterEngine ??
            throw new InvalidOperationException("A.E.G.I.S. antimatter engine is not initialized.");
        return engine.Refuel(requestedGrams);
    }

    public bool TryGenerateEnergyFromAntimatter(float requestedGrams)
    {
        if (_isDefeated ||
            P2PNetworkManager.Instance is { IsNetworkActive: true, IsHost: false })
        {
            return false;
        }

        AntimatterEngineSystem engine = _antimatterEngine ??
            throw new InvalidOperationException("A.E.G.I.S. antimatter engine is not initialized.");
        if (!engine.TryGenerateEnergy(
                requestedGrams,
                MaximumEnergy - Energy,
                out float generatedEnergy))
        {
            return false;
        }

        Energy = Mathf.Min(MaximumEnergy, Energy + generatedEnergy);
        return true;
    }

    public void TakeDamage(float amount) => ApplyDamage(amount);

    private void OnAegisUnleashedRequested()
    {
        bool inCombat = GlobalManager.Instance.CurrentState == GameState.Combat;
        if (_unleashed is { } unleashed)
            TryActivateUnleashed(unleashed.SelectedMode, inCombat);
    }

    private Vector3 GetNearestEnemyDirection(float delta)
    {
        _enemyRefreshRemaining -= delta;
        if (_enemyRefreshRemaining <= 0.0f ||
            (_nearestEnemy is not null && !GodotObject.IsInstanceValid(_nearestEnemy)))
        {
            RefreshNearestEnemy();
            _enemyRefreshRemaining = EnemyRefreshIntervalSeconds;
        }

        if (_nearestEnemy is null)
            return Vector3.Zero;

        Vector3 direction = _nearestEnemy.GlobalPosition - GlobalPosition;
        direction.Y = 0.0f;
        if (direction.LengthSquared() <= Mathf.Epsilon)
            return Vector3.Zero;

        direction = direction.Normalized();
        LookAt(GlobalPosition + direction, Vector3.Up);
        return direction;
    }

    private void RefreshNearestEnemy()
    {
        _nearestEnemy = null;
        float nearestDistanceSquared = float.PositiveInfinity;
        foreach (Node node in GetTree().GetNodesInGroup("Enemies"))
        {
            if (node is not Node3D enemy || enemy == this ||
                !GodotObject.IsInstanceValid(enemy))
            {
                continue;
            }

            float distanceSquared = GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition);
            if (distanceSquared < nearestDistanceSquared)
            {
                _nearestEnemy = enemy;
                nearestDistanceSquared = distanceSquared;
            }
        }
    }

    private void EjectPilot()
    {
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
        EmitSignal(SignalName.PilotEjected);
        QueueFree();
    }
}
