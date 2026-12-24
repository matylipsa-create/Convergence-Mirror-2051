using System;
using System.Collections.Generic;
using ConquerOfDarkness;
using Convergence.Core;
using Convergence.Visuals;
using Godot;
using Sinerys.Vision.Modes.Horde;

namespace Convergence.Binders;

public enum ArtbinderBranch : byte
{
    None,
    C,
    D,
    F
}

public enum ArtbinderRule : byte
{
    None,
    PerformanceContention,
    BossSpriteBudget,
    TensionVisualResponse,
    CelStyleEnforcement,
    BiasMarginTieBreak
}

public readonly record struct ArtbinderBiasSnapshot(
    long BranchCA,
    long BranchCB,
    long BranchDA,
    long BranchDB,
    long BranchFA,
    long BranchFB);

public readonly record struct ArtbinderDecision(
    bool IsLowFpsVisualThrottleRequired,
    bool IsBossSprite128BudgetAllowed,
    bool IsVisualBiasDominant,
    bool IsLinearCelStyleEnforced,
    bool IsVfxPoolPressureHigh,
    bool IsBossTextureBudgetAvailable,
    ArtbinderBranch SelectedBranch,
    ArtbinderRule AppliedRule,
    int ActiveEnemyLimit,
    int ActiveVfxCount,
    ArtbinderBranch BiasWinner,
    double BiasShare,
    double BiasMargin)
{
    public bool IsLowFpsScalingActive => IsLowFpsVisualThrottleRequired;
    public bool IsBossTextureEligible => IsBossSprite128BudgetAllowed;
    public bool IsBiasThresholdMet => IsVisualBiasDominant;
    public bool IsPerformanceFallbackActive =>
        IsLowFpsVisualThrottleRequired || IsVfxPoolPressureHigh ||
        SelectedBranch == ArtbinderBranch.F;
}

public static class ArtbinderRules
{
    public const int LowFpsThreshold = 45;
    public const int NormalEnemyLimit = 14;
    public const int LowFpsEnemyLimit = 10;
    public const int BossTextureSize = 128;
    public const int BossTextureBytesPerPixel = 4;
    public const int VfxPoolCapacity = InkParticleSystem.MaximumActiveVisualEffects;
    public const int VfxPoolPressureThreshold = InkParticleSystem.VisualEffectPressureThreshold;
    public const long EstimatedBossSpriteBytes =
        (BossTextureSize * (long)BossTextureSize * BossTextureBytesPerPixel * 4L + 2L) / 3L;
    public const long MaximumBossTextureBudgetBytes = 32L * 1024L * 1024L;
    public const double BiasThreshold = 0.60;

    public static int GetActiveEnemyLimit(int fps) =>
        fps > 0 && fps < LowFpsThreshold ? LowFpsEnemyLimit : NormalEnemyLimit;

    public static long GetBossTextureBudget(PerformanceProfile profile) =>
        profile switch
        {
            PerformanceProfile.Boost60 => EstimatedBossSpriteBytes,
            PerformanceProfile.Boost90 or PerformanceProfile.Fps120Plus or
                PerformanceProfile.MaxQuality => MaximumBossTextureBudgetBytes,
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };

    public static bool IsBossTextureReservationAllowed(
        bool isBoss,
        bool lowFps,
        int width,
        int height,
        int bytesPerPixel,
        long reservedBytes,
        long budgetBytes)
    {
        if (reservedBytes < 0 || budgetBytes < 0)
            throw new ArgumentOutOfRangeException(nameof(reservedBytes));
        if (!isBoss ||
            lowFps ||
            width != BossTextureSize ||
            height != BossTextureSize ||
            bytesPerPixel != BossTextureBytesPerPixel)
        {
            return false;
        }

        return EstimatedBossSpriteBytes <= budgetBytes - reservedBytes;
    }

    public static ArtbinderDecision Evaluate(
        int fps,
        bool isBoss,
        bool bossTextureBudgetAvailable,
        int activeVfxCount,
        float tension,
        bool isLinearCelStyleEnforced,
        in ArtbinderBiasSnapshot bias,
        bool bossSpriteAlreadyReserved = false)
    {
        ValidateBias(bias);
        if (activeVfxCount is < 0 or > VfxPoolCapacity)
            throw new ArgumentOutOfRangeException(nameof(activeVfxCount));
        if (!float.IsFinite(tension) || tension is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(tension));

        bool lowFps = fps > 0 && fps < LowFpsThreshold;
        bool vfxPressureHigh = activeVfxCount >= VfxPoolPressureThreshold;
        bool bossSpriteAllowed = isBoss && !lowFps &&
            (bossTextureBudgetAvailable || bossSpriteAlreadyReserved);
        BiasScore biasWinner = default;
        SelectGreaterMargin(
            GetBias(bias.BranchCA, bias.BranchCB, ArtbinderBranch.C),
            ref biasWinner);
        SelectGreaterMargin(
            GetBias(bias.BranchDA, bias.BranchDB, ArtbinderBranch.D),
            ref biasWinner);
        SelectGreaterMargin(
            GetBias(bias.BranchFA, bias.BranchFB, ArtbinderBranch.F),
            ref biasWinner);
        bool biasDominant = biasWinner.IsQualified;
        ArtbinderBranch selectedBranch;
        ArtbinderRule rule;

        if (lowFps || vfxPressureHigh)
        {
            selectedBranch = ArtbinderBranch.C;
            rule = ArtbinderRule.PerformanceContention;
        }
        else if (bossSpriteAllowed)
        {
            selectedBranch = ArtbinderBranch.D;
            rule = ArtbinderRule.BossSpriteBudget;
        }
        else if (biasDominant)
        {
            selectedBranch = biasWinner.Branch;
            rule = tension >= 0.7f && selectedBranch == ArtbinderBranch.F
                ? ArtbinderRule.TensionVisualResponse
                : ArtbinderRule.BiasMarginTieBreak;
        }
        else if (tension >= 0.7f)
        {
            selectedBranch = ArtbinderBranch.F;
            rule = ArtbinderRule.TensionVisualResponse;
        }
        else if (!isLinearCelStyleEnforced)
        {
            selectedBranch = ArtbinderBranch.F;
            rule = ArtbinderRule.CelStyleEnforcement;
        }
        else
        {
            selectedBranch = ArtbinderBranch.C;
            rule = ArtbinderRule.None;
        }

        return new ArtbinderDecision(
            lowFps,
            bossSpriteAllowed,
            biasDominant,
            isLinearCelStyleEnforced,
            vfxPressureHigh,
            bossTextureBudgetAvailable,
            selectedBranch,
            rule,
            GetActiveEnemyLimit(fps),
            activeVfxCount,
            biasDominant ? biasWinner.Branch : ArtbinderBranch.None,
            biasDominant ? biasWinner.Share : 0.0,
            biasDominant ? biasWinner.Margin : double.NegativeInfinity);
    }

    private static BiasScore GetBias(long a, long b, ArtbinderBranch branch)
    {
        double total = (double)a + b;
        if (total == 0.0)
            return default;

        double share = a / total;
        double margin = share - BiasThreshold;
        return new BiasScore(branch, share, margin, margin >= 0.0);
    }

    private static void SelectGreaterMargin(BiasScore candidate, ref BiasScore winner)
    {
        if (candidate.IsQualified &&
            (!winner.IsQualified || candidate.Margin > winner.Margin))
        {
            winner = candidate;
        }
    }

    private static void ValidateBias(in ArtbinderBiasSnapshot bias)
    {
        if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
            bias.BranchDA < 0 || bias.BranchDB < 0 ||
            bias.BranchFA < 0 || bias.BranchFB < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bias));
        }
    }

    private readonly record struct BiasScore(
        ArtbinderBranch Branch,
        double Share,
        double Margin,
        bool IsQualified);
}

public partial class ArtbinderSynapseAgent : Node, ISynapseAgent
{
    private const float FpsCheckInterval = 1.0f;
    private const float VisualUpdateInterval = 0.2f;
    private const float PlayerLookupInterval = 0.5f;
    private const float HighTensionThreshold = 0.7f;
    private const int LowFpsParticleLimit = 128;

    private readonly HashSet<ulong> _bossTextureReservations = new(4);
    private readonly Dictionary<ulong, BossSpriteLease> _bossSpriteLeases = new(2);
    private float _fpsCheckTimer;
    private float _visualUpdateTimer;
    private float _playerLookupTimer;
    private bool _wasTensionHigh;
    private bool _wasBelowLowFpsThreshold;
    private float _currentTension;
    private PlayerController? _player;
    private HordeModeController? _hordeController;
    private InkParticleSystem? _inkParticleSystem;
    private StyleManager? _styleManager;
    private PixelArtRenderer? _pixelArtRenderer;
    private int _originalMaxParticles;
    private bool _hasOriginalParticleLimit;
    private bool _isShutdown;
    private PerformanceProfile _hardwareProfile = PerformanceProfile.Boost60;
    private long _reservedBossTextureBytes;
    private long _branchCA;
    private long _branchCB;
    private long _branchDA;
    private long _branchDB;
    private long _branchFA;
    private long _branchFB;
    private bool _lastBossRequest;
    private bool _lastBossBudgetAllowed;
    private ulong _lastBossOwnerId;

    public string AgentName => "Artbinder_Synapse";
    public AgentBias Bias => AgentBias.Immersion;
    public bool IsActive { get; set; } = true;
    public int CurrentFps { get; private set; }
    public HorrorLevel CurrentHorror { get; private set; } = HorrorLevel.Calm;
    public float HorrorIntensity { get; private set; }
    public bool IsLowFpsVisualThrottleRequired { get; private set; }
    public bool IsBossSprite128BudgetAllowed { get; private set; }
    public bool IsVisualBiasDominant { get; private set; }
    public bool IsLinearCelStyleEnforced { get; private set; }
    public bool IsVfxPoolPressureHigh { get; private set; }
    public bool IsLowFpsScalingActive => IsLowFpsVisualThrottleRequired;
    public bool IsBossTextureLeaseActive => _bossTextureReservations.Count > 0;
    public bool IsBiasThresholdMet => IsVisualBiasDominant;
    public bool IsBossTextureBudgetAvailable { get; private set; } = true;
    public bool IsPerformanceFallbackActive =>
        IsLowFpsVisualThrottleRequired || IsVfxPoolPressureHigh ||
        CurrentDecision.SelectedBranch == ArtbinderBranch.F;
    public long ReservedBossTextureBytes => _reservedBossTextureBytes;
    public long BossTextureBudgetBytes => GetCurrentBossTextureBudget();
    public ArtbinderDecision CurrentDecision { get; private set; }

    public void InitializeSynapse()
    {
        _isShutdown = false;
        ConfigureVisualStyle();
        _inkParticleSystem = GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem");
        HardwareCapabilityDetector? hardware = GetNodeOrNull<HardwareCapabilityDetector>(
            "/root/HardwareCapabilityDetector");
        if (hardware is not null)
            SetHardwareProfile(hardware.RecommendedProfile);

        UpdateBossTextureBudgetAvailability();
        ReevaluateDecision();
        ApplyPerformanceDecision();
        GD.Print($"[{AgentName}] Inicializado. Monitoreando FPS y recursos visuales.");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        HorrorIntensity = float.IsFinite(telemetry.HorrorIntensity)
            ? Mathf.Clamp(telemetry.HorrorIntensity, 0.0f, 1.0f)
            : 0.0f;
        _currentTension = float.IsFinite(telemetry.CurrentTensionLevel)
            ? Mathf.Clamp(telemetry.CurrentTensionLevel, 0.0f, 1.0f)
            : 0.0f;
        _visualUpdateTimer -= (float)delta;
        if (_visualUpdateTimer <= 0.0f)
        {
            _visualUpdateTimer = VisualUpdateInterval;
            // Managed flag first: IsInstanceValid(_player) on a freed native
            // instance throws ObjectDisposedException instead of returning
            // false (Godot 4.7 C#). IsTeardownStarted is a plain bool field.
            if (_player is null || _player.IsTeardownStarted || !GodotObject.IsInstanceValid(_player))
            {
                _playerLookupTimer -= VisualUpdateInterval;
                if (_playerLookupTimer <= 0.0f)
                {
                    _playerLookupTimer = PlayerLookupInterval;
                    _player = GetTree().GetFirstNodeInGroup("Player") as PlayerController;
                }
            }

            float tensionJitter = _currentTension >= HighTensionThreshold ||
                CurrentDecision.SelectedBranch == ArtbinderBranch.F
                ? Mathf.Max(_currentTension, 0.35f)
                : 0.0f;
            // Same managed-flag guard as the lookup above: after a teardown
            // the lookup leaves _player null, but a stale non-null reference
            // here would throw ObjectDisposedException inside the setter.
            if (_player is not null && !_player.IsTeardownStarted)
                _player.SetHorrorVisualJitter(Mathf.Max(HorrorIntensity, tensionJitter));
        }

        bool isTensionHigh = _currentTension >= HighTensionThreshold;
        if (isTensionHigh && !_wasTensionHigh)
            GD.Print("[Artbinder] Tensión alta. Trazos de tinta agresivos.");
        _wasTensionHigh = isTensionHigh;

        _fpsCheckTimer += (float)delta;
        if (_fpsCheckTimer < FpsCheckInterval)
            return;

        _fpsCheckTimer %= FpsCheckInterval;
        CurrentFps = (int)Engine.GetFramesPerSecond();
        bool belowLowFpsThreshold = CurrentFps < ArtbinderRules.LowFpsThreshold;
        if (belowLowFpsThreshold && !_wasBelowLowFpsThreshold)
        {
            GD.Print(
                $"[Artbinder] FPS {CurrentFps} dropped below performance threshold " +
                $"{ArtbinderRules.LowFpsThreshold}.");
        }
        else if (!belowLowFpsThreshold && _wasBelowLowFpsThreshold)
        {
            GD.Print($"[Artbinder] FPS recovered to {CurrentFps}.");
        }

        _wasBelowLowFpsThreshold = belowLowFpsThreshold;
        int activeVfxCount = _inkParticleSystem is not null &&
            GodotObject.IsInstanceValid(_inkParticleSystem)
                ? _inkParticleSystem.ActiveVisualEffectCount
                : 0;
        bool performanceStable =
            ArtbinderRules.GetActiveEnemyLimit(CurrentFps) == ArtbinderRules.NormalEnemyLimit &&
            activeVfxCount < ArtbinderRules.VfxPoolPressureThreshold;
        RecordBiasSample(ArtbinderBranch.C, performanceStable);
        RecordBiasSample(ArtbinderBranch.F, isTensionHigh);
        UpdateBossTextureBudgetAvailability();
        ReevaluateDecision();
        ApplyPerformanceDecision();
    }

    public void SetLowFpsThreshold(float lowFpsThreshold)
    {
        if (!float.IsFinite(lowFpsThreshold) ||
            lowFpsThreshold != ArtbinderRules.LowFpsThreshold)
        {
            throw new ArgumentOutOfRangeException(nameof(lowFpsThreshold));
        }
    }

    public void SetHardwareProfile(PerformanceProfile profile)
    {
        if (!Enum.IsDefined(profile))
            throw new ArgumentOutOfRangeException(nameof(profile));

        _hardwareProfile = profile;
        UpdateBossTextureBudgetAvailability();
        ReevaluateDecision();
    }

    public void BindHordeController(HordeModeController controller)
    {
        ArgumentNullException.ThrowIfNull(controller);
        _hordeController = controller;
        ApplyPerformanceDecision();
    }

    public void UnbindHordeController(HordeModeController controller)
    {
        if (ReferenceEquals(_hordeController, controller))
            _hordeController = null;
    }

    public bool TryReserveBossTextureBudget(
        ulong ownerId,
        bool isBoss,
        int width = ArtbinderRules.BossTextureSize,
        int height = ArtbinderRules.BossTextureSize,
        int bytesPerPixel = ArtbinderRules.BossTextureBytesPerPixel)
    {
        if (ownerId == 0)
            throw new ArgumentOutOfRangeException(nameof(ownerId));
        if (!isBoss)
        {
            _lastBossRequest = false;
            _lastBossBudgetAllowed = false;
            _lastBossOwnerId = 0;
            ReevaluateDecision();
            return false;
        }
        if (_bossTextureReservations.Contains(ownerId))
        {
            _lastBossRequest = isBoss;
            _lastBossOwnerId = ownerId;
            _lastBossBudgetAllowed = isBoss &&
                !IsLowFpsVisualThrottleRequired;
            ReevaluateDecision();
            return true;
        }

        UpdateBossTextureBudgetAvailability();
        bool allowed = ArtbinderRules.IsBossTextureReservationAllowed(
            isBoss,
            IsLowFpsVisualThrottleRequired,
            width,
            height,
            bytesPerPixel,
            _reservedBossTextureBytes,
            GetCurrentBossTextureBudget());
        _lastBossRequest = isBoss;
        _lastBossOwnerId = ownerId;
        _lastBossBudgetAllowed = allowed;
        if (allowed)
        {
            _bossTextureReservations.Add(ownerId);
            _reservedBossTextureBytes += ArtbinderRules.EstimatedBossSpriteBytes;
        }

        UpdateBossTextureBudgetAvailability();
        RecordBiasSample(ArtbinderBranch.D, allowed);
        RecordBiasSample(ArtbinderBranch.F, !allowed);
        ReevaluateDecision();
        return allowed;
    }

    public bool TryLoadBossSprite(
        ulong ownerId,
        bool isBoss,
        string resourcePath,
        Sprite2D target)
    {
        ArgumentNullException.ThrowIfNull(resourcePath);
        ArgumentNullException.ThrowIfNull(target);
        if (ownerId == 0)
            throw new ArgumentOutOfRangeException(nameof(ownerId));
        if (!isBoss || !GodotObject.IsInstanceValid(target))
            return false;
        if (!resourcePath.StartsWith("res://", StringComparison.Ordinal))
            throw new ArgumentException("Boss sprite paths must use res://.", nameof(resourcePath));
        if (_bossSpriteLeases.ContainsKey(ownerId))
            return true;
        if (IsLowFpsVisualThrottleRequired)
        {
            _lastBossRequest = true;
            _lastBossBudgetAllowed = false;
            RecordBiasSample(ArtbinderBranch.D, favorsA: false);
            ReevaluateDecision();
            return false;
        }
        if (!TryReserveBossTextureBudget(ownerId, isBoss))
            return false;
        if (!ResourceLoader.Exists(resourcePath))
        {
            ReleaseBossTextureBudget(ownerId);
            GD.PushWarning($"[Artbinder] Boss sprite resource was not found: '{resourcePath}'.");
            return false;
        }

        Texture2D? texture = ResourceLoader.Load<Texture2D>(
            resourcePath,
            string.Empty,
            ResourceLoader.CacheMode.Ignore);
        if (texture is null)
        {
            ReleaseBossTextureBudget(ownerId);
            GD.PushWarning($"[Artbinder] Boss sprite resource could not be loaded: '{resourcePath}'.");
            return false;
        }
        if (texture.GetWidth() != ArtbinderRules.BossTextureSize ||
            texture.GetHeight() != ArtbinderRules.BossTextureSize)
        {
            ReleaseBossTextureBudget(ownerId);
            GD.PushWarning(
                $"[Artbinder] Boss sprites must be exactly {ArtbinderRules.BossTextureSize}x" +
                $"{ArtbinderRules.BossTextureSize}: '{resourcePath}'.");
            return false;
        }

        Texture2D? previousTexture = target.Texture;
        CanvasItem.TextureFilterEnum previousFilter = target.TextureFilter;
        target.Texture = texture;
        target.TextureFilter = CanvasItem.TextureFilterEnum.Linear;
        _bossSpriteLeases.Add(
            ownerId,
            new BossSpriteLease(target, texture, previousTexture, previousFilter));
        RecordBiasSample(ArtbinderBranch.D, favorsA: true);
        ReevaluateDecision();
        return true;
    }

    public bool ReleaseBossTextureBudget(ulong ownerId)
    {
        bool released = false;
        if (_bossSpriteLeases.Remove(ownerId, out BossSpriteLease lease))
        {
            if (GodotObject.IsInstanceValid(lease.Target))
            {
                if (lease.Target.Texture == lease.Texture)
                    lease.Target.Texture = lease.PreviousTexture;
                lease.Target.TextureFilter = lease.PreviousFilter;
            }

            released = true;
        }

        if (_bossTextureReservations.Remove(ownerId))
        {
            _reservedBossTextureBytes -= ArtbinderRules.EstimatedBossSpriteBytes;
            released = true;
        }
        if (!released)
            return false;

        UpdateBossTextureBudgetAvailability();
        if (_lastBossOwnerId == ownerId)
        {
            _lastBossRequest = false;
            _lastBossBudgetAllowed = false;
            _lastBossOwnerId = 0;
        }
        ReevaluateDecision();
        return true;
    }

    public void RecordBiasSample(ArtbinderBranch branch, bool favorsA)
    {
        switch (branch)
        {
            case ArtbinderBranch.C:
                IncrementBias(ref _branchCA, ref _branchCB, favorsA);
                break;
            case ArtbinderBranch.D:
                IncrementBias(ref _branchDA, ref _branchDB, favorsA);
                break;
            case ArtbinderBranch.F:
                IncrementBias(ref _branchFA, ref _branchFB, favorsA);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(branch));
        }
    }

    public void OnHorrorLevelChanged(HorrorLevel level, float intensity)
    {
        if (!float.IsFinite(intensity) || intensity is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(intensity));

        CurrentHorror = level;
        HorrorIntensity = intensity;
        GD.Print($"[Artbinder] Visual instability target: {level} ({intensity:0.00}).");
    }

    public void ShutdownSynapse()
    {
        if (_isShutdown)
            return;

        _isShutdown = true;
        if (_player is not null && !_player.IsTeardownStarted)
            _player.SetHorrorVisualJitter(0.0f);
        _player = null;
        if (_hordeController is not null &&
            GodotObject.IsInstanceValid(_hordeController))
        {
            _hordeController.SetPerformanceEnemyLimit(ArtbinderRules.NormalEnemyLimit);
        }
        _hordeController = null;
        RestoreInkParticleLimit();
        UnloadAllBossSprites();
        if (_styleManager is not null && GodotObject.IsInstanceValid(_styleManager))
            _styleManager.StyleChanged -= OnStyleChanged;
        _styleManager = null;
        _pixelArtRenderer = null;
        HorrorIntensity = 0.0f;
        UpdateBossTextureBudgetAvailability();
        _lastBossRequest = false;
        _lastBossBudgetAllowed = false;
        _lastBossOwnerId = 0;
    }

    private void ApplyPerformanceDecision()
    {
        int enemyLimit = IsLowFpsVisualThrottleRequired
            ? ArtbinderRules.LowFpsEnemyLimit
            : ArtbinderRules.NormalEnemyLimit;
        _hordeController?.SetPerformanceEnemyLimit(enemyLimit);

        bool throttleParticles =
            IsLowFpsVisualThrottleRequired || IsVfxPoolPressureHigh;
        if (throttleParticles)
        {
            if (_inkParticleSystem is null ||
                !GodotObject.IsInstanceValid(_inkParticleSystem))
                _inkParticleSystem = GetNodeOrNull<InkParticleSystem>("/root/InkParticleSystem");

            if (_inkParticleSystem is not null && !_hasOriginalParticleLimit)
            {
                _originalMaxParticles = _inkParticleSystem.MaxParticles;
                _hasOriginalParticleLimit = true;
            }

            if (_inkParticleSystem is not null && _hasOriginalParticleLimit)
            {
                _inkParticleSystem.MaxParticles = Math.Min(
                    _originalMaxParticles,
                    LowFpsParticleLimit);
                _inkParticleSystem.TrimParticlesToLimit();
            }
        }
        else
        {
            RestoreInkParticleLimit();
        }
    }

    private void RestoreInkParticleLimit()
    {
        if (_inkParticleSystem is not null &&
            GodotObject.IsInstanceValid(_inkParticleSystem) &&
            _hasOriginalParticleLimit)
        {
            _inkParticleSystem.MaxParticles = _originalMaxParticles;
            _inkParticleSystem.TrimParticlesToLimit();
        }

        _inkParticleSystem = null;
        _hasOriginalParticleLimit = false;
    }

    private void UpdateBossTextureBudgetAvailability()
    {
        IsBossTextureBudgetAvailable =
            ArtbinderRules.EstimatedBossSpriteBytes <=
            GetCurrentBossTextureBudget() - _reservedBossTextureBytes;
    }

    private long GetCurrentBossTextureBudget() =>
        ArtbinderRules.GetBossTextureBudget(_hardwareProfile);

    private void ReevaluateDecision()
    {
        CurrentDecision = ArtbinderRules.Evaluate(
            CurrentFps,
            _lastBossRequest,
            IsBossTextureBudgetAvailable,
            _inkParticleSystem is not null &&
                GodotObject.IsInstanceValid(_inkParticleSystem)
                ? _inkParticleSystem.ActiveVisualEffectCount
                : 0,
            _currentTension,
            IsLinearCelStyleEnforced,
            new ArtbinderBiasSnapshot(
                _branchCA,
                _branchCB,
                _branchDA,
                _branchDB,
                _branchFA,
                _branchFB),
            _lastBossBudgetAllowed &&
                _bossTextureReservations.Contains(_lastBossOwnerId));
        IsLowFpsVisualThrottleRequired =
            CurrentDecision.IsLowFpsVisualThrottleRequired;
        IsBossSprite128BudgetAllowed =
            CurrentDecision.IsBossSprite128BudgetAllowed;
        IsVisualBiasDominant = CurrentDecision.IsVisualBiasDominant;
        IsLinearCelStyleEnforced = CurrentDecision.IsLinearCelStyleEnforced;
        IsVfxPoolPressureHigh = CurrentDecision.IsVfxPoolPressureHigh;
        IsBossTextureBudgetAvailable = CurrentDecision.IsBossTextureBudgetAvailable;
    }

    private void ConfigureVisualStyle()
    {
        _styleManager = GetNodeOrNull<StyleManager>("/root/StyleManager");
        _pixelArtRenderer = GetNodeOrNull<PixelArtRenderer>("/root/PixelArtRenderer");
        if (_styleManager is not null)
        {
            _styleManager.StyleChanged += OnStyleChanged;
            if (_styleManager.CurrentStyle != Style.CellShade)
                _styleManager.ApplyStyle(Style.CellShade);
        }

        _pixelArtRenderer?.SetEnabled(false);
        IsLinearCelStyleEnforced = _styleManager?.CurrentStyle == Style.CellShade &&
            (_pixelArtRenderer is null || !_pixelArtRenderer.IsEnabled);
    }

    private void OnStyleChanged(int style)
    {
        if (!Enum.IsDefined(typeof(Style), style))
            throw new ArgumentOutOfRangeException(nameof(style));

        if ((Style)style != Style.CellShade)
        {
            _styleManager?.ApplyStyle(Style.CellShade);
            return;
        }

        _pixelArtRenderer?.SetEnabled(false);
        IsLinearCelStyleEnforced =
            _styleManager?.CurrentStyle == Style.CellShade &&
            (_pixelArtRenderer is null || !_pixelArtRenderer.IsEnabled);
        ReevaluateDecision();
    }

    private void UnloadAllBossSprites()
    {
        foreach (ulong ownerId in _bossSpriteLeases.Keys)
        {
            if (_bossSpriteLeases.TryGetValue(ownerId, out BossSpriteLease lease) &&
                GodotObject.IsInstanceValid(lease.Target))
            {
                if (lease.Target.Texture == lease.Texture)
                    lease.Target.Texture = lease.PreviousTexture;
                lease.Target.TextureFilter = lease.PreviousFilter;
            }
        }

        _bossSpriteLeases.Clear();
        _bossTextureReservations.Clear();
        _reservedBossTextureBytes = 0;
        _lastBossRequest = false;
        _lastBossBudgetAllowed = false;
    }

    private static void IncrementBias(ref long a, ref long b, bool favorsA)
    {
        ref long counter = ref (favorsA ? ref a : ref b);
        if (counter < long.MaxValue)
            counter++;
    }

    private readonly record struct BossSpriteLease(
        Sprite2D Target,
        Texture2D Texture,
        Texture2D? PreviousTexture,
        CanvasItem.TextureFilterEnum PreviousFilter);
}
