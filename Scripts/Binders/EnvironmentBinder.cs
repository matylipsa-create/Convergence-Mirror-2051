using System;
using ConquerOfDarkness;
using Convergence.Core;
using Godot;
using Sinerys.Vision.World;
using GodotEnvironment = Godot.Environment;

namespace Convergence.Binders;

public enum EnvironmentBranch : byte
{
    None,
    C,
    D,
    F
}

public enum EnvironmentRule : byte
{
    None,
    HoldWithinWaveBlock,
    VisualTargetsUnavailable,
    PartialVisualFallback,
    AudioFallback,
    BiasDominance,
    BlockRotation
}

public readonly record struct EnvironmentBiasSnapshot(
    long BranchCA,
    long BranchCB,
    long BranchDA,
    long BranchDB,
    long BranchFA,
    long BranchFB);

public readonly record struct EnvironmentDecision(
    bool IsBlockBoundary,
    bool HasTileTarget,
    bool HasSkyboxTarget,
    bool HasAudioTargets,
    bool IsBiasThresholdMet,
    int BlockIndex,
    EnvironmentBranch SelectedBranch,
    EnvironmentRule AppliedRule,
    EnvironmentBranch BiasWinner,
    double BiasShare,
    double BiasMargin)
{
    public bool ShouldApply =>
        IsBlockBoundary && (HasTileTarget || HasSkyboxTarget);
}

public readonly record struct EnvironmentTransitionPreset(
    string BiomeId,
    Color GroundColor,
    Color SkyColor,
    Color FogColor,
    float FogDensity,
    MusicMood MusicMood,
    HorrorLevel HorrorLevel);

public static class EnvironmentRules
{
    public const int WavesPerBlock = 5;
    public const double BiasThreshold = 0.60;
    public const float HighTensionThreshold = 0.60f;
    public const float HighHorrorThreshold = 0.60f;

    public static EnvironmentDecision Evaluate(
        int completedWave,
        bool hasTileTarget,
        bool hasSkyboxTarget,
        bool hasAudioTargets,
        in EnvironmentBiasSnapshot bias)
    {
        if (completedWave <= 0 || completedWave > 1000)
            throw new ArgumentOutOfRangeException(nameof(completedWave));
        ValidateBias(bias);

        bool isBlockBoundary = completedWave % WavesPerBlock == 0;
        int blockIndex = (completedWave - 1) / WavesPerBlock + 1;
        BiasScore winner = default;
        SelectGreaterShare(GetBias(bias.BranchCA, bias.BranchCB, EnvironmentBranch.C), ref winner);
        SelectGreaterShare(GetBias(bias.BranchDA, bias.BranchDB, EnvironmentBranch.D), ref winner);
        SelectGreaterShare(GetBias(bias.BranchFA, bias.BranchFB, EnvironmentBranch.F), ref winner);

        EnvironmentBranch branch;
        EnvironmentRule rule;
        if (!isBlockBoundary)
        {
            branch = EnvironmentBranch.C;
            rule = EnvironmentRule.HoldWithinWaveBlock;
        }
        else if (!hasTileTarget && !hasSkyboxTarget)
        {
            branch = EnvironmentBranch.F;
            rule = EnvironmentRule.VisualTargetsUnavailable;
        }
        else if (hasTileTarget != hasSkyboxTarget)
        {
            branch = EnvironmentBranch.D;
            rule = EnvironmentRule.PartialVisualFallback;
        }
        else if (!hasAudioTargets)
        {
            branch = winner.IsQualified ? winner.Branch : GetRotatingBranch(blockIndex);
            rule = EnvironmentRule.AudioFallback;
        }
        else if (winner.IsQualified)
        {
            branch = winner.Branch;
            rule = EnvironmentRule.BiasDominance;
        }
        else
        {
            branch = GetRotatingBranch(blockIndex);
            rule = EnvironmentRule.BlockRotation;
        }

        return new EnvironmentDecision(
            isBlockBoundary,
            hasTileTarget,
            hasSkyboxTarget,
            hasAudioTargets,
            winner.IsQualified,
            blockIndex,
            branch,
            rule,
            winner.IsQualified ? winner.Branch : EnvironmentBranch.None,
            winner.IsQualified ? winner.Share : 0.0,
            winner.IsQualified ? winner.Margin : double.NegativeInfinity);
    }

    public static EnvironmentTransitionPreset GetPreset(EnvironmentBranch branch) => branch switch
    {
        EnvironmentBranch.C => new EnvironmentTransitionPreset(
            "bosque_ciego",
            new Color(0.12f, 0.18f, 0.15f),
            new Color(0.18f, 0.28f, 0.36f),
            new Color(0.28f, 0.38f, 0.42f),
            0.015f,
            MusicMood.Pursuit,
            HorrorLevel.Unease),
        EnvironmentBranch.D => new EnvironmentTransitionPreset(
            "costa_hundida",
            new Color(0.10f, 0.19f, 0.23f),
            new Color(0.08f, 0.18f, 0.30f),
            new Color(0.12f, 0.28f, 0.38f),
            0.024f,
            MusicMood.Combat,
            HorrorLevel.Dread),
        EnvironmentBranch.F => new EnvironmentTransitionPreset(
            "ciudad_ceniza",
            new Color(0.22f, 0.16f, 0.17f),
            new Color(0.30f, 0.12f, 0.16f),
            new Color(0.38f, 0.18f, 0.18f),
            0.038f,
            MusicMood.Inferno,
            HorrorLevel.Terror),
        _ => throw new ArgumentOutOfRangeException(nameof(branch))
    };

    private static EnvironmentBranch GetRotatingBranch(int blockIndex) =>
        (blockIndex % 3) switch
        {
            1 => EnvironmentBranch.C,
            2 => EnvironmentBranch.D,
            _ => EnvironmentBranch.F
        };

    private static BiasScore GetBias(long a, long b, EnvironmentBranch branch)
    {
        double total = (double)a + b;
        double share = total > 0.0 ? a / total : 0.0;
        double margin = share - BiasThreshold;
        return new BiasScore(branch, share, margin, share >= BiasThreshold);
    }

    private static void SelectGreaterShare(BiasScore candidate, ref BiasScore winner)
    {
        if (candidate.IsQualified && (!winner.IsQualified || candidate.Share > winner.Share))
            winner = candidate;
    }

    private static void ValidateBias(in EnvironmentBiasSnapshot bias)
    {
        if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
            bias.BranchDA < 0 || bias.BranchDB < 0 ||
            bias.BranchFA < 0 || bias.BranchFB < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bias));
        }
    }

    private readonly record struct BiasScore(
        EnvironmentBranch Branch,
        double Share,
        double Margin,
        bool IsQualified);
}

public partial class EnvironmentBinder : Node, ISynapseAgent
{
    private readonly long[] _biasA = new long[3];
    private readonly long[] _biasB = new long[3];
    private StandardMaterial3D? _tileMaterial;
    private MeshInstance3D? _tileVisual;
    private PlayerCenteredTerrainVisual? _terrainVisual;
    private WorldEnvironment? _worldEnvironment;
    private Camera3D? _camera;
    private GodotEnvironment? _originalEnvironment;
    private GodotEnvironment? _previousCameraEnvironment;
    private GodotEnvironment? _skyEnvironment;
    private MusicDirector? _musicDirector;
    private MusicSfXBinderAgent? _musicSfxBinder;
    private HorrorDirector? _horrorDirector;
    private Orchestrator? _orchestrator;
    private bool _configured;
    private bool _initialized;
    private bool _warnedMissingVisual;
    private bool _warnedMissingAudio;
    private int _lastCompletedWave;

    public const string AgentId = "Environment_Binder";

    public string AgentName => AgentId;
    public AgentBias Bias => AgentBias.Immersion;
    public bool IsActive { get; set; } = true;
    public EnvironmentDecision CurrentDecision { get; private set; }
    public EnvironmentTransitionPreset? CurrentPreset { get; private set; }
    public string CurrentBiomeId { get; private set; } = "pampa_mutada";
    public int AppliedTransitionCount { get; private set; }
    public StandardMaterial3D? BoundTileMaterial => _tileMaterial;
    public WorldEnvironment? BoundWorldEnvironment => _worldEnvironment;
    public MusicDirector? BoundMusicDirector => IsValid(_musicDirector) ? _musicDirector : null;
    public HorrorDirector? BoundHorrorDirector => IsValid(_horrorDirector) ? _horrorDirector : null;
    public MusicSfXBinderAgent? BoundMusicSfxBinder => IsValid(_musicSfxBinder) ? _musicSfxBinder : null;

    public void Configure(
        StandardMaterial3D tileMaterial,
        MeshInstance3D tileVisual,
        PlayerCenteredTerrainVisual terrainVisual,
        WorldEnvironment worldEnvironment,
        Camera3D? camera,
        MusicDirector? musicDirector,
        MusicSfXBinderAgent? musicSfxBinder,
        HorrorDirector? horrorDirector)
    {
        if (_configured || IsInsideTree())
            throw new InvalidOperationException("EnvironmentBinder must be configured once before entering the scene tree.");
        ArgumentNullException.ThrowIfNull(tileMaterial);
        ArgumentNullException.ThrowIfNull(tileVisual);
        ArgumentNullException.ThrowIfNull(terrainVisual);
        ArgumentNullException.ThrowIfNull(worldEnvironment);

        _tileMaterial = tileMaterial;
        _tileVisual = tileVisual;
        _terrainVisual = terrainVisual;
        _worldEnvironment = worldEnvironment;
        _originalEnvironment = worldEnvironment.Environment;
        _camera = camera;
        _previousCameraEnvironment = camera?.Environment;
        _musicDirector = musicDirector;
        _musicSfxBinder = musicSfxBinder;
        _horrorDirector = horrorDirector;
        _orchestrator = Orchestrator.Instance;

        _skyEnvironment = worldEnvironment.Environment?.Duplicate() as GodotEnvironment
            ?? new GodotEnvironment();
        worldEnvironment.Environment = _skyEnvironment;
        if (_camera is not null)
            _camera.Environment = _skyEnvironment;

        _configured = true;
    }

    public void InitializeSynapse()
    {
        if (!_configured)
            throw new InvalidOperationException("EnvironmentBinder has not been configured.");

        Array.Clear(_biasA);
        Array.Clear(_biasB);
        _lastCompletedWave = 0;
        _initialized = true;
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry) { }

    public EnvironmentDecision ProcessWaveCompleted(int completedWave)
    {
        if (!_initialized)
            throw new InvalidOperationException("EnvironmentBinder is not initialized.");
        if (completedWave != _lastCompletedWave + 1)
            throw new ArgumentOutOfRangeException(
                nameof(completedWave),
                "Completed waves must be observed once, in ascending order.");

        _lastCompletedWave = completedWave;
        RecordPressureSample();
        EnvironmentDecision decision = EnvironmentRules.Evaluate(
            completedWave,
            HasTileTarget(),
            HasSkyboxTarget(),
            HasAudioTargets(),
            CreateBiasSnapshot());
        CurrentDecision = decision;

        if (!decision.IsBlockBoundary)
            return decision;
        if (!decision.ShouldApply)
        {
            if (!_warnedMissingVisual)
            {
                GD.PushWarning("[EnvironmentBinder] No cached tile or skybox target is available at a wave-block boundary.");
                _warnedMissingVisual = true;
            }
            return decision;
        }

        if ((!decision.HasTileTarget || !decision.HasSkyboxTarget) && !_warnedMissingVisual)
        {
            GD.PushWarning("[EnvironmentBinder] Applying a partial visual transition because one environment target is unavailable.");
            _warnedMissingVisual = true;
        }
        if (!decision.HasAudioTargets && !_warnedMissingAudio)
        {
            GD.PushWarning("[EnvironmentBinder] Audio binders are unavailable; applying the visual transition only.");
            _warnedMissingAudio = true;
        }

        EnvironmentTransitionPreset preset = EnvironmentRules.GetPreset(decision.SelectedBranch);
        ApplyPreset(preset, decision);
        CurrentPreset = preset;
        CurrentBiomeId = preset.BiomeId;
        AppliedTransitionCount++;
        PublishTransition(completedWave, decision, preset);
        return decision;
    }

    public void ShutdownSynapse()
    {
        if (IsValid(_musicDirector))
            _musicDirector!.ClearMoodOverride();
        if (IsValid(_horrorDirector))
            _horrorDirector!.SetHorrorLevel(HorrorLevel.Calm);
        else if (IsValid(_musicSfxBinder))
            _musicSfxBinder!.OnHorrorLevelChanged(HorrorLevel.Calm, 0.0f);

        if (_worldEnvironment is not null && GodotObject.IsInstanceValid(_worldEnvironment))
            _worldEnvironment.Environment = _originalEnvironment;
        if (_camera is not null && GodotObject.IsInstanceValid(_camera))
            _camera.Environment = _previousCameraEnvironment;

        _skyEnvironment = null;
        _initialized = false;
        Array.Clear(_biasA);
        Array.Clear(_biasB);
    }

    private void ApplyPreset(EnvironmentTransitionPreset preset, EnvironmentDecision decision)
    {
        if (decision.HasTileTarget)
        {
            _tileMaterial!.AlbedoColor = preset.GroundColor;
            _terrainVisual!.RefreshMaterials(_tileVisual!);
        }

        if (decision.HasSkyboxTarget)
        {
            _skyEnvironment!.BackgroundMode = GodotEnvironment.BGMode.Color;
            _skyEnvironment.BackgroundColor = preset.SkyColor;
            _skyEnvironment.FogEnabled = true;
            _skyEnvironment.FogLightColor = preset.FogColor;
            _skyEnvironment.FogDensity = preset.FogDensity;
        }

        if (IsValid(_musicDirector))
            _musicDirector!.SetMood(preset.MusicMood);
        if (IsValid(_horrorDirector))
            _horrorDirector!.SetHorrorLevel(preset.HorrorLevel);
        else if (IsValid(_musicSfxBinder))
            _musicSfxBinder!.OnHorrorLevelChanged(preset.HorrorLevel, GetHorrorIntensity(preset.HorrorLevel));
    }

    private void RecordPressureSample()
    {
        float tension = IsValid(_musicSfxBinder)
            ? _musicSfxBinder!.CurrentTension
            : Mathf.Clamp(_orchestrator?.CrisisTension ?? 0.0f, 0.0f, 1.0f);
        HorrorLevel horror = IsValid(_horrorDirector)
            ? _horrorDirector!.CurrentHorror
            : IsValid(_musicSfxBinder)
                ? _musicSfxBinder!.CurrentHorror
                : HorrorLevel.Calm;
        float intensity = IsValid(_horrorDirector)
            ? _horrorDirector!.CurrentIntensity
            : IsValid(_musicSfxBinder)
                ? _musicSfxBinder!.HorrorIntensity
                : 0.0f;

        EnvironmentBranch selected = horror is HorrorLevel.Dread or HorrorLevel.Terror ||
            intensity >= EnvironmentRules.HighHorrorThreshold
                ? EnvironmentBranch.F
                : tension >= EnvironmentRules.HighTensionThreshold
                    ? EnvironmentBranch.D
                    : EnvironmentBranch.C;
        for (int index = 0; index < 3; index++)
        {
            EnvironmentBranch branch = (EnvironmentBranch)(index + 1);
            long[] counts = selected == branch ? _biasA : _biasB;
            if (counts[index] < long.MaxValue)
                counts[index]++;
        }
    }

    private EnvironmentBiasSnapshot CreateBiasSnapshot() => new(
        _biasA[0], _biasB[0],
        _biasA[1], _biasB[1],
        _biasA[2], _biasB[2]);

    private bool HasTileTarget() =>
        IsValid(_tileMaterial) && IsValid(_tileVisual) && IsValid(_terrainVisual);

    private bool HasSkyboxTarget() =>
        IsValid(_worldEnvironment) && IsValid(_skyEnvironment);

    private bool HasAudioTargets() =>
        IsValid(_musicDirector) || IsValid(_horrorDirector) || IsValid(_musicSfxBinder);

    private void PublishTransition(
        int completedWave,
        EnvironmentDecision decision,
        EnvironmentTransitionPreset preset)
    {
        _orchestrator?.RaiseGameEvent(
            new StringName("environment.block_changed"),
            new Godot.Collections.Dictionary
            {
                ["wave"] = completedWave,
                ["block"] = decision.BlockIndex,
                ["branch"] = decision.SelectedBranch.ToString(),
                ["biome_id"] = preset.BiomeId
            });
    }

    private static float GetHorrorIntensity(HorrorLevel level) => level switch
    {
        HorrorLevel.Calm => 0.0f,
        HorrorLevel.Unease => 0.25f,
        HorrorLevel.Dread => 0.6f,
        HorrorLevel.Terror => 0.95f,
        _ => throw new ArgumentOutOfRangeException(nameof(level))
    };

    private static bool IsValid(GodotObject? instance) =>
        instance is not null && GodotObject.IsInstanceValid(instance);
}
