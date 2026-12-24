using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ConquerOfDarkness.Data;
using ConquerOfDarkness.Equipment;
using Convergence.Core;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.Binders;

public enum AegisAssemblyBranch : byte
{
    None,
    C,
    D,
    F
}

public enum AegisAssemblyRule : byte
{
    None,
    MissingShapeCatalog,
    MissingArtPalette,
    MissingSavedProgress,
    BiasDominance,
    EffectiveLoadoutFallback,
    CompleteLoadoutBaseline
}

public readonly record struct AegisAssemblyBiasSnapshot(
    long BranchCA,
    long BranchCB,
    long BranchDA,
    long BranchDB,
    long BranchFA,
    long BranchFB);

public readonly record struct AegisAssemblyDecision(
    bool HasShapeCatalog,
    bool HasArtPalette,
    bool HasSavedProgress,
    bool HasExplicitCompleteLoadout,
    bool IsBiasThresholdMet,
    AegisAssemblyBranch SelectedBranch,
    AegisAssemblyRule AppliedRule,
    AegisAssemblyBranch BiasWinner,
    double BiasShare,
    double BiasMargin);

public static class AegisAssemblyRules
{
    public const double BiasThreshold = 0.60;

    public static AegisAssemblyDecision Evaluate(
        bool hasShapeCatalog,
        bool hasArtPalette,
        bool hasSavedProgress,
        bool hasExplicitCompleteLoadout,
        in AegisAssemblyBiasSnapshot bias)
    {
        ValidateBias(bias);

        BiasScore winner = default;
        SelectGreaterMargin(
            GetBias(bias.BranchCA, bias.BranchCB, AegisAssemblyBranch.C),
            ref winner);
        SelectGreaterMargin(
            GetBias(bias.BranchDA, bias.BranchDB, AegisAssemblyBranch.D),
            ref winner);
        SelectGreaterMargin(
            GetBias(bias.BranchFA, bias.BranchFB, AegisAssemblyBranch.F),
            ref winner);

        AegisAssemblyBranch branch;
        AegisAssemblyRule rule;
        if (!hasShapeCatalog)
        {
            branch = AegisAssemblyBranch.F;
            rule = AegisAssemblyRule.MissingShapeCatalog;
        }
        else if (!hasArtPalette)
        {
            branch = AegisAssemblyBranch.F;
            rule = AegisAssemblyRule.MissingArtPalette;
        }
        else if (!hasSavedProgress)
        {
            branch = AegisAssemblyBranch.F;
            rule = AegisAssemblyRule.MissingSavedProgress;
        }
        else if (winner.IsQualified)
        {
            branch = winner.Branch;
            rule = AegisAssemblyRule.BiasDominance;
        }
        else if (!hasExplicitCompleteLoadout)
        {
            branch = AegisAssemblyBranch.D;
            rule = AegisAssemblyRule.EffectiveLoadoutFallback;
        }
        else
        {
            branch = AegisAssemblyBranch.C;
            rule = AegisAssemblyRule.CompleteLoadoutBaseline;
        }

        bool biasThresholdMet = winner.IsQualified;
        return new AegisAssemblyDecision(
            hasShapeCatalog,
            hasArtPalette,
            hasSavedProgress,
            hasExplicitCompleteLoadout,
            biasThresholdMet,
            branch,
            rule,
            biasThresholdMet ? winner.Branch : AegisAssemblyBranch.None,
            biasThresholdMet ? winner.Share : 0.0,
            biasThresholdMet ? winner.Margin : double.NegativeInfinity);
    }

    private static void ValidateBias(in AegisAssemblyBiasSnapshot bias)
    {
        if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
            bias.BranchDA < 0 || bias.BranchDB < 0 ||
            bias.BranchFA < 0 || bias.BranchFB < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bias));
        }
    }

    private static BiasScore GetBias(long a, long b, AegisAssemblyBranch branch)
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

    private readonly record struct BiasScore(
        AegisAssemblyBranch Branch,
        double Share,
        double Margin,
        bool IsQualified);
}

public partial class AegisAssemblyBinder : Node3D, ISynapseAgent
{
    private enum AssemblyPreparationStage : byte
    {
        ShapeCatalog,
        ArtPalette,
        PlayerProgress,
        RequestMaterial,
        PollMaterial,
        Complete
    }

    public const int MaxPartsPerCycle = 1;

    private const string BaseMaterialPath = "res://Assets/Materials/AegisBase.tres";
    private static readonly JsonSerializerOptions AssemblyJsonOptions =
        new() { PropertyNameCaseInsensitive = true };
    private readonly Dictionary<string, ShaderMaterial> _materials = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<AegisCustomizationSlot, Mesh> _loadoutMeshes = new();
    private readonly List<MeshInstance3D> _generatedParts = new();
    private readonly List<LoadoutVisualPart> _loadoutVisualPlan = new();
    private readonly long[] _biasA = new long[3];
    private readonly long[] _biasB = new long[3];
    private bool _initialized;
    private bool _assemblyDataReady;
    private AssemblyPreparationStage _assemblyPreparationStage;
    private SceneTree? _assemblyStartTree;
    private SceneTree? _assemblyBuildTree;
    private ShapeCatalog? _shapeCatalog;
    private string? _shapeCatalogSourcePath;
    private ArtDirectionPalette? _artPalette;
    private string? _artPaletteSourcePath;
    private PlayerProgressData? _progress;
    private string? _selectedColorKey;
    private ShaderMaterial? _baseMaterial;
    private int _partIndex;
    private int _loadoutPartIndex;
    private bool _isWatchingVisibility;
    private Node3D? _visibilitySource;

    [Export]
    public string ShapesCatalogPath { get; set; } = "res://Data/Aegis/shapes_catalog.json";

    [Export]
    public string PalettePath { get; set; } = "res://Data/Aegis/art_direction_palette.json";

    public string AgentName => "Aegis_Assembly_Synapse";
    public AgentBias Bias => AgentBias.Performance;
    public bool IsActive { get; set; } = true;
    public bool IsAssemblyComplete => _initialized;
    public int GeneratedPartCount => _generatedParts.Count;
    public int LastCyclePartsCreated { get; private set; }
    public int MaxPartsCreatedInCycle { get; private set; }
    public AegisAssemblyDecision CurrentDecision { get; private set; }
    public AegisAssemblyBiasSnapshot BiasSnapshot => new(
        _biasA[0],
        _biasB[0],
        _biasA[1],
        _biasB[1],
        _biasA[2],
        _biasB[2]);

    public override void _Ready()
    {
        if (IsVisibleInTree())
        {
            RegisterWithOrchestrator();
        }
        else
        {
            _isWatchingVisibility = true;
            VisibilityChanged += OnVisibilityChanged;
            _visibilitySource = GetParent<Node3D>();
            if (_visibilitySource is not null)
                _visibilitySource.VisibilityChanged += OnVisibilityChanged;
        }

        ScheduleAssemblyPreparation();
    }


    private void BuildNextAssemblyPart()
    {
        SceneTree? tree = _assemblyBuildTree;
        if (tree is null)
            return;
        if (_initialized || !_assemblyDataReady)
        {
            tree.ProcessFrame -= BuildNextAssemblyPart;
            _assemblyBuildTree = null;
            return;
        }

        if (_shapeCatalog is null || _artPalette is null || _artPalette.Palette is null ||
            _progress is null || _selectedColorKey is null || _baseMaterial is null)
        {
            throw new InvalidOperationException("AEGIS assembly data was not prepared before part generation.");
        }

        ShapeCatalog catalog = _shapeCatalog
            ?? throw new InvalidOperationException("AEGIS shape catalog was not loaded.");
        ArtDirectionPalette palette = _artPalette;
        Dictionary<string, string?> paletteMap = palette.Palette;
        string selectedColorKey = _selectedColorKey;
        ShaderMaterial baseMaterial = _baseMaterial;
        if (catalog.ChassisParts is null)
            throw new InvalidDataException($"Shape catalog '{ShapesCatalogPath}' contains no chassis parts.");

        int createdThisCycle = 0;
        if (_partIndex < catalog.ChassisParts.Count)
        {
            ChassisPart? part = catalog.ChassisParts[_partIndex];
            if (part is null)
                throw new InvalidDataException("Chassis part entries cannot be null.");

            string partId = part.Id ?? string.Empty;
            if (string.IsNullOrWhiteSpace(partId))
                throw new InvalidDataException($"Chassis part '{partId}' has an invalid id.");

            string colorKey = part.PaletteColor ?? string.Empty;
            if (string.IsNullOrWhiteSpace(colorKey) ||
                !paletteMap.TryGetValue(colorKey, out string? colorHex) ||
                string.IsNullOrWhiteSpace(colorHex))
            {
                throw new InvalidDataException(
                    $"Chassis part '{partId}' references unknown palette color '{colorKey}'.");
            }

            bool usesAegisPaint =
                string.Equals(colorKey, "metal", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(colorKey, "steel_blue", StringComparison.OrdinalIgnoreCase);
            string materialColorKey = usesAegisPaint ? selectedColorKey : colorKey;
            if (!paletteMap.TryGetValue(materialColorKey, out string? materialColorHex) ||
                string.IsNullOrWhiteSpace(materialColorHex))
            {
                throw new InvalidDataException(
                    $"Chassis part '{partId}' resolves to unknown palette color '{materialColorKey}'.");
            }

            Mesh mesh = CreateMesh(part, partId);
            var meshInstance = new MeshInstance3D
            {
                Name = partId,
                Mesh = mesh,
                Position = ReadPosition(part, partId)
            };
            meshInstance.MaterialOverride = GetMaterial(baseMaterial, materialColorKey, materialColorHex);
            AddChild(meshInstance);
            _generatedParts.Add(meshInstance);
            _partIndex++;
            createdThisCycle++;
        }
        else if (_loadoutPartIndex < _loadoutVisualPlan.Count)
        {
            AddLoadoutVisual(
                _loadoutVisualPlan[_loadoutPartIndex],
                baseMaterial,
                paletteMap,
                selectedColorKey);
            _loadoutPartIndex++;
            createdThisCycle++;
        }

        LastCyclePartsCreated = createdThisCycle;
        MaxPartsCreatedInCycle = Math.Max(MaxPartsCreatedInCycle, createdThisCycle);
        if (_partIndex >= catalog.ChassisParts.Count &&
            _loadoutPartIndex >= _loadoutVisualPlan.Count)
        {
            _initialized = true;
            IsActive = false;
            tree.ProcessFrame -= BuildNextAssemblyPart;
            _assemblyBuildTree = null;
            GD.Print($"[{AgentName}] Ensambladas {_generatedParts.Count} piezas desde JSON.");
        }
    }

    private bool ProcessAssemblyPreparationStep()
    {
        switch (_assemblyPreparationStage)
        {
            case AssemblyPreparationStage.ShapeCatalog:
                LoadShapeCatalog();
                _assemblyPreparationStage = AssemblyPreparationStage.ArtPalette;
                return false;
            case AssemblyPreparationStage.ArtPalette:
                LoadArtPalette();
                _assemblyPreparationStage = AssemblyPreparationStage.PlayerProgress;
                return false;
            case AssemblyPreparationStage.PlayerProgress:
                PreparePlayerProgress();
                _assemblyPreparationStage = AssemblyPreparationStage.RequestMaterial;
                return false;
            case AssemblyPreparationStage.RequestMaterial:
                RequestBaseMaterial();
                return false;
            case AssemblyPreparationStage.PollMaterial:
                if (!PollBaseMaterial())
                    return false;
                _assemblyPreparationStage = AssemblyPreparationStage.Complete;
                return false;
            case AssemblyPreparationStage.Complete:
                _partIndex = 0;
                _loadoutPartIndex = 0;
                return true;
            default:
                throw new InvalidOperationException(
                    $"Unsupported AEGIS preparation stage '{_assemblyPreparationStage}'.");
        }
    }

    private void LoadShapeCatalog()
    {
        if (_shapeCatalog is null ||
            !string.Equals(_shapeCatalogSourcePath, ShapesCatalogPath, StringComparison.Ordinal))
        {
            _shapeCatalog = ReadJson<ShapeCatalog>(ShapesCatalogPath);
            _shapeCatalogSourcePath = ShapesCatalogPath;
        }

        ShapeCatalog catalog = _shapeCatalog;
        if (catalog.ChassisParts is null || catalog.ChassisParts.Count == 0)
            throw new InvalidDataException($"Shape catalog '{ShapesCatalogPath}' contains no chassis parts.");

        var seenPartIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ChassisPart? part in catalog.ChassisParts)
        {
            if (part is null)
                throw new InvalidDataException("Chassis part entries cannot be null.");
            string partId = part.Id ?? string.Empty;
            if (string.IsNullOrWhiteSpace(partId) || !seenPartIds.Add(partId))
                throw new InvalidDataException($"Chassis part '{partId}' has an invalid or duplicated id.");
        }
    }

    private void LoadArtPalette()
    {
        if (_artPalette is null ||
            !string.Equals(_artPaletteSourcePath, PalettePath, StringComparison.Ordinal))
        {
            _artPalette = ReadJson<ArtDirectionPalette>(PalettePath);
            _artPaletteSourcePath = PalettePath;
        }

        ArtDirectionPalette palette = _artPalette
            ?? throw new InvalidOperationException("AEGIS art palette was not loaded.");
        if (palette.Palette is null)
            throw new InvalidDataException($"Art palette '{PalettePath}' contains no palette colors.");
    }

    private void PreparePlayerProgress()
    {
        ShapeCatalog catalog = _shapeCatalog
            ?? throw new InvalidOperationException("AEGIS shape catalog was not loaded.");
        ArtDirectionPalette palette = _artPalette
            ?? throw new InvalidOperationException("AEGIS art palette was not loaded.");
        Dictionary<string, string?> paletteMap = palette.Palette
            ?? throw new InvalidDataException($"Art palette '{PalettePath}' contains no palette colors.");
        SaveManager saveManager = GetNodeOrNull<SaveManager>("/root/SaveManager")
            ?? throw new InvalidOperationException("AEGIS assembly requires the SaveManager autoload.");
        PlayerProgressStore progressStore = GetNodeOrNull<PlayerProgressStore>("/root/PlayerProgressStore")
            ?? throw new InvalidOperationException("AEGIS assembly requires the PlayerProgressStore autoload.");
        PlayerProgressData progress = progressStore.CurrentProgress;
        progress.Validate();
        string selectedColorKey = saveManager.CurrentData.AegisColor;
        if (!paletteMap.TryGetValue(selectedColorKey, out string? selectedColorHex) ||
            string.IsNullOrWhiteSpace(selectedColorHex))
        {
            throw new InvalidDataException(
                $"Saved AEGIS color '{selectedColorKey}' is not defined in palette '{PalettePath}'.");
        }

        Dictionary<AegisCustomizationSlot, string> effectiveLoadout =
            AegisCustomizationManager.GetEffectiveLoadout(
                progress.EquippedAegisPieces,
                progress.AegisArchetype);
        bool hasExplicitCompleteLoadout =
            progress.EquippedAegisPieces.Count == effectiveLoadout.Count;
        if (hasExplicitCompleteLoadout)
        {
            foreach ((AegisCustomizationSlot slot, string pieceId) in effectiveLoadout)
            {
                if (!progress.EquippedAegisPieces.TryGetValue(slot, out string? savedPiece) ||
                    !string.Equals(savedPiece, pieceId, StringComparison.Ordinal))
                {
                    hasExplicitCompleteLoadout = false;
                    break;
                }
            }
        }

        _loadoutVisualPlan.Clear();
        for (int slotIndex = (int)AegisCustomizationSlot.Arms;
             slotIndex <= (int)AegisCustomizationSlot.ArmorPlate;
             slotIndex++)
        {
            AegisCustomizationSlot slot = (AegisCustomizationSlot)slotIndex;
            if (!effectiveLoadout.TryGetValue(slot, out string? pieceId))
                continue;

            AegisPieceDefinition definition = AegisCustomizationManager.GetPieceDefinition(pieceId);
            if (!paletteMap.TryGetValue(definition.PaletteColor, out string? pieceColorHex) ||
                string.IsNullOrWhiteSpace(pieceColorHex))
            {
                throw new InvalidDataException(
                    $"A.E.G.I.S. palette is missing loadout color '{definition.PaletteColor}'.");
            }
            _loadoutVisualPlan.Add(new LoadoutVisualPart(slot, pieceId, false));
            if (slot == AegisCustomizationSlot.Arms)
                _loadoutVisualPlan.Add(new LoadoutVisualPart(slot, pieceId, true));
        }

        RecordAssemblyBiasSample(
            hasExplicitCompleteLoadout ? AegisAssemblyBranch.C : AegisAssemblyBranch.D);
        AegisAssemblyBiasSnapshot bias = BiasSnapshot;
        CurrentDecision = AegisAssemblyRules.Evaluate(
            catalog.ChassisParts is { Count: > 0 },
            paletteMap.Count > 0,
            true,
            hasExplicitCompleteLoadout,
            in bias);

        _progress = progress;
        _selectedColorKey = selectedColorKey;
    }

    private void RequestBaseMaterial()
    {
        if (_baseMaterial is not null)
        {
            _assemblyPreparationStage = AssemblyPreparationStage.Complete;
            return;
        }

        Error requestResult = ResourceLoader.LoadThreadedRequest(
            BaseMaterialPath,
            "ShaderMaterial",
            useSubThreads: true);
        if (requestResult != Error.Ok && requestResult != Error.Busy)
        {
            throw new InvalidDataException(
                $"Could not start AEGIS base material load '{BaseMaterialPath}' " +
                $"(error: {requestResult}).");
        }

        _assemblyPreparationStage = AssemblyPreparationStage.PollMaterial;
    }

    private bool PollBaseMaterial()
    {
        ResourceLoader.ThreadLoadStatus status =
            ResourceLoader.LoadThreadedGetStatus(BaseMaterialPath);
        if (status == ResourceLoader.ThreadLoadStatus.InProgress)
            return false;
        if (status != ResourceLoader.ThreadLoadStatus.Loaded)
        {
            throw new InvalidDataException(
                $"AEGIS base material load failed for '{BaseMaterialPath}' (status: {status}).");
        }

        _baseMaterial = ResourceLoader.LoadThreadedGet(BaseMaterialPath) as ShaderMaterial
            ?? throw new InvalidDataException(
                $"Loaded AEGIS base material is not a ShaderMaterial: '{BaseMaterialPath}'.");
        return true;
    }

    public override void _ExitTree()
    {
        StopAssemblyPreparation();
        StopWatchingVisibility();
        AIOrchestrator.Instance?.UnregisterAgent(this);
    }

    private void OnVisibilityChanged()
    {
        if (!IsVisibleInTree())
            return;

        StopWatchingVisibility();
        RegisterWithOrchestrator();
    }

    private void StopWatchingVisibility()
    {
        if (!_isWatchingVisibility)
            return;

        VisibilityChanged -= OnVisibilityChanged;
        if (_visibilitySource is not null && GodotObject.IsInstanceValid(_visibilitySource))
            _visibilitySource.VisibilityChanged -= OnVisibilityChanged;
        _visibilitySource = null;
        _isWatchingVisibility = false;
    }

    private void RegisterWithOrchestrator()
    {
        AIOrchestrator orchestrator = AIOrchestrator.Instance
            ?? throw new InvalidOperationException("AegisAssemblyBinder requires the AIOrchestrator autoload.");
        orchestrator.RegisterAgent(this);
    }

    public void InitializeSynapse()
    {
        ScheduleAssemblyPreparation();
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
    }

    public void ShutdownSynapse()
    {
        StopAssemblyPreparation();
        foreach (MeshInstance3D part in _generatedParts)
        {
            if (GodotObject.IsInstanceValid(part))
                part.QueueFree();
        }

        _generatedParts.Clear();
        _materials.Clear();
        _loadoutMeshes.Clear();
        _initialized = false;
        _assemblyDataReady = false;
        _assemblyPreparationStage = AssemblyPreparationStage.ShapeCatalog;
        _progress = null;
        _selectedColorKey = null;
        _partIndex = 0;
        _loadoutPartIndex = 0;
        _loadoutVisualPlan.Clear();
        LastCyclePartsCreated = 0;
        MaxPartsCreatedInCycle = 0;
        CurrentDecision = default;
    }

    public void RefreshAssembly()
    {
        if (_initialized ||
            _assemblyDataReady ||
            _assemblyStartTree is not null ||
            _assemblyBuildTree is not null)
            ShutdownSynapse();
        InitializeSynapse();
    }

    private void ScheduleAssemblyPreparation()
    {
        if (_initialized ||
            _assemblyStartTree is not null ||
            _assemblyBuildTree is not null ||
            !IsInsideTree())
            return;

        SceneTree tree = GetTree();
        if (_assemblyDataReady)
        {
            _assemblyBuildTree = tree;
            tree.ProcessFrame += BuildNextAssemblyPart;
            return;
        }

        _assemblyStartTree = tree;
        _assemblyPreparationStage = AssemblyPreparationStage.ShapeCatalog;
        tree.ProcessFrame += PrepareAssemblyAfterTransitionFrame;
    }

    private void PrepareAssemblyAfterTransitionFrame()
    {
        SceneTree? tree = _assemblyStartTree;
        if (tree is null)
            return;

        tree.ProcessFrame -= PrepareAssemblyAfterTransitionFrame;
        _assemblyStartTree = null;
        if (!IsInsideTree())
            return;

        if (!ProcessAssemblyPreparationStep())
        {
            _assemblyStartTree = tree;
            tree.ProcessFrame += PrepareAssemblyAfterTransitionFrame;
            return;
        }

        _assemblyDataReady = true;
        _assemblyBuildTree = tree;
        tree.ProcessFrame += BuildNextAssemblyPart;
    }

    private void StopAssemblyPreparation()
    {
        if (_assemblyStartTree is not null)
        {
            _assemblyStartTree.ProcessFrame -= PrepareAssemblyAfterTransitionFrame;
            _assemblyStartTree = null;
        }
        if (_assemblyBuildTree is not null)
        {
            _assemblyBuildTree.ProcessFrame -= BuildNextAssemblyPart;
            _assemblyBuildTree = null;
        }
    }

    private void AddLoadoutVisual(
        LoadoutVisualPart loadoutPart,
        ShaderMaterial baseMaterial,
        Dictionary<string, string?> palette,
        string selectedColorKey)
    {
        AegisCustomizationSlot slot = loadoutPart.Slot;
        string pieceId = loadoutPart.PieceId;
        AegisPieceDefinition definition = AegisCustomizationManager.GetPieceDefinition(pieceId);
        string colorKey = GetLoadoutColorKey(pieceId);
        if (!palette.TryGetValue(colorKey, out string? colorHex) || string.IsNullOrWhiteSpace(colorHex))
            throw new InvalidDataException($"A.E.G.I.S. palette is missing loadout color '{colorKey}'.");
        bool usesAegisPaint =
            string.Equals(colorKey, "metal", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(colorKey, "steel_blue", StringComparison.OrdinalIgnoreCase);
        string materialColorKey = usesAegisPaint
            ? selectedColorKey
            : colorKey;
        if (!palette.TryGetValue(materialColorKey, out string? materialColorHex) ||
            string.IsNullOrWhiteSpace(materialColorHex))
        {
            throw new InvalidDataException(
                $"A.E.G.I.S. loadout piece '{pieceId}' resolves to unknown palette color '{materialColorKey}'.");
        }

        if (!_loadoutMeshes.TryGetValue(slot, out Mesh? mesh))
        {
            mesh = CreateLoadoutMesh(slot, definition);
            _loadoutMeshes.Add(slot, mesh);
        }

        Vector3 position = GetLoadoutPosition(slot);

        if (loadoutPart.IsOppositeArm)
            position.X = -position.X;

        var meshInstance = new MeshInstance3D
        {
            Name = loadoutPart.IsOppositeArm
                ? $"Loadout_{slot}_{pieceId}_Opposite"
                : $"Loadout_{slot}_{pieceId}",
            Mesh = mesh,
            Position = position,
            MaterialOverride = GetMaterial(baseMaterial, materialColorKey, materialColorHex)
        };
        AddChild(meshInstance);
        _generatedParts.Add(meshInstance);
    }

    private static Mesh CreateLoadoutMesh(
        AegisCustomizationSlot slot,
        AegisPieceDefinition definition)
    {
        return slot switch
        {
            AegisCustomizationSlot.Arms =>
                new BoxMesh { Size = new Vector3(0.34f, 0.28f, 0.48f) },
            AegisCustomizationSlot.Torso =>
                new BoxMesh { Size = new Vector3(0.58f, 0.34f, 0.12f) },
            AegisCustomizationSlot.Legs =>
                new BoxMesh { Size = new Vector3(0.58f, 0.18f, 0.42f) },
            AegisCustomizationSlot.Core =>
                new SphereMesh { Radius = 0.14f, Height = 0.28f, RadialSegments = 12, Rings = 8 },
            AegisCustomizationSlot.Weapon => new BoxMesh
            {
                Size = definition.WeightClass switch
                {
                    AegisWeightClass.Light => new Vector3(0.12f, 0.12f, 0.46f),
                    AegisWeightClass.Medium => new Vector3(0.18f, 0.16f, 0.72f),
                    AegisWeightClass.Heavy => new Vector3(0.28f, 0.24f, 0.92f),
                    _ => throw new ArgumentOutOfRangeException(nameof(definition.WeightClass))
                }
            },
            AegisCustomizationSlot.Shield =>
                new BoxMesh { Size = new Vector3(0.14f, 0.62f, 0.5f) },
            AegisCustomizationSlot.Unleashed => new CylinderMesh
            {
                TopRadius = 0.015f,
                BottomRadius = 0.17f,
                Height = 0.32f,
                RadialSegments = 8
            },
            AegisCustomizationSlot.Frame => new BoxMesh
            {
                Size = GetWeightClassSize(
                    definition.WeightClass,
                    new Vector3(0.54f, 0.72f, 0.3f),
                    new Vector3(0.68f, 0.82f, 0.38f),
                    new Vector3(0.82f, 0.94f, 0.46f))
            },
            AegisCustomizationSlot.ArmorPlate => new BoxMesh
            {
                Size = GetWeightClassSize(
                    definition.WeightClass,
                    new Vector3(0.48f, 0.42f, 0.08f),
                    new Vector3(0.58f, 0.52f, 0.12f),
                    new Vector3(0.68f, 0.62f, 0.16f))
            },
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "Unknown A.E.G.I.S. slot.")
        };
    }

    private static Vector3 GetLoadoutPosition(AegisCustomizationSlot slot) =>
        slot switch
        {
            AegisCustomizationSlot.Arms => new Vector3(0.46f, 1.38f, -0.13f),
            AegisCustomizationSlot.Torso => new Vector3(0.0f, 1.15f, -0.24f),
            AegisCustomizationSlot.Legs => new Vector3(0.0f, 0.48f, -0.11f),
            AegisCustomizationSlot.Core => new Vector3(0.0f, 1.2f, -0.31f),
            AegisCustomizationSlot.Weapon => new Vector3(0.58f, 0.99f, -0.43f),
            AegisCustomizationSlot.Shield => new Vector3(-0.75f, 1.07f, 0.0f),
            AegisCustomizationSlot.Unleashed => new Vector3(0.0f, 1.84f, 0.0f),
            AegisCustomizationSlot.Frame => new Vector3(0.0f, 1.12f, 0.08f),
            AegisCustomizationSlot.ArmorPlate => new Vector3(0.0f, 1.13f, -0.25f),
            _ => throw new ArgumentOutOfRangeException(nameof(slot), slot, "Unknown A.E.G.I.S. slot.")
        };

    private static Vector3 GetWeightClassSize(
        AegisWeightClass weightClass,
        Vector3 light,
        Vector3 medium,
        Vector3 heavy) =>
        weightClass switch
        {
            AegisWeightClass.Light => light,
            AegisWeightClass.Medium => medium,
            AegisWeightClass.Heavy => heavy,
            _ => throw new ArgumentOutOfRangeException(nameof(weightClass))
        };

    private void RecordAssemblyBiasSample(AegisAssemblyBranch observedBranch)
    {
        int observedIndex = (int)observedBranch - 1;
        for (int branchIndex = 0; branchIndex < _biasA.Length; branchIndex++)
        {
            long[] counts = branchIndex == observedIndex ? _biasA : _biasB;
            if (counts[branchIndex] < long.MaxValue)
                counts[branchIndex]++;
        }
    }

    private readonly record struct LoadoutVisualPart(
        AegisCustomizationSlot Slot,
        string PieceId,
        bool IsOppositeArm);

    private static string GetLoadoutColorKey(string pieceId) =>
        AegisCustomizationManager.GetPieceDefinition(pieceId).PaletteColor;

    private ShaderMaterial GetMaterial(ShaderMaterial baseMaterial, string colorKey, string colorHex)
    {
        if (_materials.TryGetValue(colorKey, out ShaderMaterial? material))
            return material;

        material = baseMaterial.Duplicate() as ShaderMaterial
            ?? throw new InvalidOperationException("Could not duplicate the AEGIS shader material.");
        material.ResourceLocalToScene = true;
        material.SetShaderParameter("albedo_color", ParseColor(colorHex));
        _materials.Add(colorKey, material);
        return material;
    }

    private static Mesh CreateMesh(ChassisPart part, string partId)
    {
        switch (part.Type ?? string.Empty)
        {
            case "BoxMesh":
                Vector3 size = ReadPositiveVector(part.Size, partId, "size");
                return new BoxMesh { Size = size };
            case "CylinderMesh":
                ValidatePositive(part.Radius, partId, "radius");
                ValidatePositive(part.Height, partId, "height");
                return new CylinderMesh
                {
                    TopRadius = part.Radius,
                    BottomRadius = part.Radius,
                    Height = part.Height,
                    RadialSegments = 12
                };
            case "SphereMesh":
                ValidatePositive(part.Radius, partId, "radius");
                return new SphereMesh
                {
                    Radius = part.Radius,
                    Height = part.Radius * 2.0f,
                    RadialSegments = 12,
                    Rings = 8
                };
            default:
                throw new InvalidDataException(
                    $"Chassis part '{partId}' uses unsupported mesh type '{part.Type}'.");
        }
    }

    private static Vector3 ReadPosition(ChassisPart part, string partId)
    {
        float[]? position = part.Position;
        if (position is null || position.Length != 3 ||
            !float.IsFinite(position[0]) ||
            !float.IsFinite(position[1]) ||
            !float.IsFinite(position[2]))
        {
            throw new InvalidDataException($"Chassis part '{partId}' must have a finite 3D position.");
        }

        return new Vector3(position[0], position[1], position[2]);
    }

    private static Vector3 ReadPositiveVector(float[]? values, string partId, string propertyName)
    {
        if (values is null || values.Length != 3)
            throw new InvalidDataException($"Chassis part '{partId}' requires three '{propertyName}' values.");

        ValidatePositive(values[0], partId, propertyName);
        ValidatePositive(values[1], partId, propertyName);
        ValidatePositive(values[2], partId, propertyName);
        return new Vector3(values[0], values[1], values[2]);
    }

    private static void ValidatePositive(float value, string partId, string propertyName)
    {
        if (!float.IsFinite(value) || value <= 0.0f)
            throw new InvalidDataException($"Chassis part '{partId}' has an invalid '{propertyName}'.");
    }

    private static Color ParseColor(string colorHex)
    {
        if (colorHex.Length != 7 || colorHex[0] != '#' ||
            !uint.TryParse(
                colorHex.AsSpan(1),
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out uint rgb))
        {
            throw new InvalidDataException($"Palette color '{colorHex}' must use #RRGGBB format.");
        }

        return new Color(
            ((rgb >> 16) & 0xFF) / 255.0f,
            ((rgb >> 8) & 0xFF) / 255.0f,
            (rgb & 0xFF) / 255.0f);
    }

    private static T ReadJson<T>(string path) where T : class
    {
        if (string.IsNullOrWhiteSpace(path) || !Godot.FileAccess.FileExists(path))
            throw new FileNotFoundException($"Required AEGIS JSON file was not found: '{path}'.");

        using Godot.FileAccess file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read)
            ?? throw new IOException($"Could not open AEGIS JSON file '{path}'.");
        try
        {
            return JsonSerializer.Deserialize<T>(
                file.GetAsText(),
                AssemblyJsonOptions)
                ?? throw new InvalidDataException($"AEGIS JSON file '{path}' is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"AEGIS JSON file '{path}' is invalid.", exception);
        }
    }

    private sealed class ShapeCatalog
    {
        public ShapeCatalog()
        {
        }

        [JsonPropertyName("chassis_parts")]
        public List<ChassisPart?>? ChassisParts { get; set; } = new();
    }

    private sealed class ChassisPart
    {
        public ChassisPart()
        {
        }

        public string? Id { get; set; } = string.Empty;
        public string? Type { get; set; } = string.Empty;
        public float[]? Size { get; set; } = Array.Empty<float>();
        public float Radius { get; set; }
        public float Height { get; set; }
        public float[]? Position { get; set; } = Array.Empty<float>();

        [JsonPropertyName("palette_color")]
        public string? PaletteColor { get; set; } = string.Empty;
    }

    private sealed class ArtDirectionPalette
    {
        public ArtDirectionPalette()
        {
        }

        public Dictionary<string, string?>? Palette { get; set; } =
            new(StringComparer.OrdinalIgnoreCase);
    }
}
