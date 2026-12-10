using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using ConquerOfDarkness;
using Convergence.Binders;
using Convergence.Core;
using Godot;

namespace Convergence.Progression;

public enum PathType
{
    None,
    White,
    Dark,
    Grey
}

public enum CoreType
{
    None,
    WhiteCore,
    DarkCore,
    GreyCore
}

public enum PathDecisionBranch : byte
{
    None,
    C,
    D,
    F
}

public enum PathDecisionRule : byte
{
    None,
    InvalidDefinitions,
    ProgressRecovery,
    GreyPathUnlocked,
    BiasDominance,
    CoreCapacity,
    WhitePath,
    DarkPath,
    PathSelection
}

public readonly record struct PathBiasSnapshot(
    long BranchCA,
    long BranchCB,
    long BranchDA,
    long BranchDB,
    long BranchFA,
    long BranchFB);

public readonly record struct PathDecision(
    bool HasValidDefinitions,
    bool HasValidProgress,
    bool HasChosenPath,
    bool HasCoreCapacity,
    bool IsBiasThresholdMet,
    PathDecisionBranch SelectedBranch,
    PathDecisionRule AppliedRule,
    PathDecisionBranch BiasWinner,
    double BiasShare,
    double BiasMargin);

public static class PathSystemRules
{
    public const double BiasThreshold = 0.60;

    public static PathDecision Evaluate(
        bool hasValidDefinitions,
        bool hasValidProgress,
        PathType currentPath,
        int ownedCoreCount,
        int maxCoreSlots,
        in PathBiasSnapshot bias)
    {
        ValidateBias(bias);
        if (!Enum.IsDefined(currentPath) || ownedCoreCount < 0 || maxCoreSlots < 0)
            throw new ArgumentOutOfRangeException(nameof(currentPath));

        BiasScore winner = default;
        SelectGreaterShare(GetBias(bias.BranchCA, bias.BranchCB, PathDecisionBranch.C), ref winner);
        SelectGreaterShare(GetBias(bias.BranchDA, bias.BranchDB, PathDecisionBranch.D), ref winner);
        SelectGreaterShare(GetBias(bias.BranchFA, bias.BranchFB, PathDecisionBranch.F), ref winner);

        PathDecisionBranch branch;
        PathDecisionRule rule;
        if (!hasValidDefinitions)
        {
            branch = PathDecisionBranch.F;
            rule = PathDecisionRule.InvalidDefinitions;
        }
        else if (!hasValidProgress)
        {
            branch = PathDecisionBranch.D;
            rule = PathDecisionRule.ProgressRecovery;
        }
        else if (currentPath == PathType.Grey)
        {
            branch = PathDecisionBranch.F;
            rule = PathDecisionRule.GreyPathUnlocked;
        }
        else if (winner.IsQualified)
        {
            branch = winner.Branch;
            rule = PathDecisionRule.BiasDominance;
        }
        else if (ownedCoreCount >= maxCoreSlots)
        {
            branch = PathDecisionBranch.D;
            rule = PathDecisionRule.CoreCapacity;
        }
        else if (currentPath == PathType.White)
        {
            branch = PathDecisionBranch.C;
            rule = PathDecisionRule.WhitePath;
        }
        else if (currentPath == PathType.Dark)
        {
            branch = PathDecisionBranch.D;
            rule = PathDecisionRule.DarkPath;
        }
        else
        {
            branch = PathDecisionBranch.C;
            rule = PathDecisionRule.PathSelection;
        }

        return new PathDecision(
            hasValidDefinitions,
            hasValidProgress,
            currentPath != PathType.None,
            ownedCoreCount < maxCoreSlots,
            winner.IsQualified,
            branch,
            rule,
            winner.IsQualified ? winner.Branch : PathDecisionBranch.None,
            winner.IsQualified ? winner.Share : 0.0,
            winner.IsQualified ? winner.Margin : double.NegativeInfinity);
    }

    private static BiasScore GetBias(long a, long b, PathDecisionBranch branch)
    {
        double total = (double)a + b;
        double share = total > 0.0 ? a / total : 0.0;
        return new BiasScore(branch, share, share - BiasThreshold, share >= BiasThreshold);
    }

    private static void SelectGreaterShare(BiasScore candidate, ref BiasScore current)
    {
        if (candidate.IsQualified && (!current.IsQualified || candidate.Share > current.Share))
            current = candidate;
    }

    private static void ValidateBias(in PathBiasSnapshot bias)
    {
        if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
            bias.BranchDA < 0 || bias.BranchDB < 0 ||
            bias.BranchFA < 0 || bias.BranchFB < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bias));
        }
    }

    private readonly record struct BiasScore(
        PathDecisionBranch Branch,
        double Share,
        double Margin,
        bool IsQualified);
}

public partial class PathSystem : Node, ISynapseAgent
{
    public const string DefinitionsPath = "res://Data/Progression/path_definitions.json";
    private const string PathProgressSavePath = "user://path_progress.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private readonly Dictionary<PathType, string> _pathLanguageKeys = new();
    private readonly long[] _biasA = new long[3];
    private readonly long[] _biasB = new long[3];
    private bool _initialized;
    private bool _progressValid = true;
    private bool _definitionsValid;
    private int _baseCoreSlots = 4;
    private int _inheritedPassiveLimit = 5;

    public string AgentName => "Path_System_Synapse";
    public AgentBias Bias => AgentBias.Gameplay;
    public bool IsActive { get; set; } = true;
    public PathDecision CurrentDecision { get; private set; }

    public PathType CurrentPath { get; private set; } = PathType.None;
    public List<CoreType> OwnedCores { get; private set; } = new();
    public List<string> InheritedPassives { get; private set; } = new();
    public int MaxCoreSlots { get; private set; } = 4;

    public override void _Ready() => InitializeSynapse();

    public void InitializeSynapse()
    {
        if (_initialized)
            return;

        LoadPathDefinitions();
        LoadPathProgress();
        _initialized = true;
        GD.Print($"[{AgentName}] Path progression initialized. Core slots: {MaxCoreSlots}");
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry) { }

    public string GetPathLanguageKey(PathType path)
    {
        if (!_definitionsValid)
            throw new InvalidOperationException("Path definitions have not been initialized.");
        return _pathLanguageKeys.TryGetValue(path, out string? key)
            ? key
            : throw new ArgumentOutOfRangeException(nameof(path));
    }

    public void SacrificeAegisAndInherit(PathType chosenPath, List<string> passives)
    {
        ArgumentNullException.ThrowIfNull(passives);
        if (!Enum.IsDefined(chosenPath) || chosenPath == PathType.None)
            throw new ArgumentOutOfRangeException(nameof(chosenPath));
        if (passives.Count > _inheritedPassiveLimit ||
            passives.Any(passive => string.IsNullOrWhiteSpace(passive) || passive.Length > 128) ||
            passives.Distinct(StringComparer.Ordinal).Count() != passives.Count)
        {
            throw new ArgumentException("Inherited passives must be unique, non-empty, and within the configured limit.",
                nameof(passives));
        }
        if (CurrentPath != PathType.None)
            return;

        CurrentPath = chosenPath;
        InheritedPassives = new List<string>(passives);
        MaxCoreSlots = Math.Max(0, _baseCoreSlots - 1);
        if (chosenPath == PathType.White)
            OwnedCores.Add(CoreType.WhiteCore);
        else if (chosenPath == PathType.Dark)
            OwnedCores.Add(CoreType.DarkCore);

        RecordPathBiasSample(MapPathToBranch(chosenPath));
        CheckGreyPathUnlock();
        SavePathProgress();
        EvaluateDecision();
    }

    public void EquipCore(CoreType core)
    {
        if (!Enum.IsDefined(core) || core == CoreType.None)
            throw new ArgumentOutOfRangeException(nameof(core));
        if (OwnedCores.Contains(core))
            return;
        if (OwnedCores.Count >= MaxCoreSlots)
        {
            GD.Print($"[{AgentName}] No core slot is available for {core}.");
            return;
        }

        OwnedCores.Add(core);
        RecordPathBiasSample(MapCoreToBranch(core));
        CheckGreyPathUnlock();
        SavePathProgress();
        EvaluateDecision();
    }

    private void LoadPathDefinitions()
    {
        if (!Godot.FileAccess.FileExists(DefinitionsPath))
            throw new FileNotFoundException($"Path definition catalog was not found: '{DefinitionsPath}'.");

        string json = Godot.FileAccess.GetFileAsString(DefinitionsPath);
        if (!JsonSynapseAgent.TryValidateContentJson(json, out string error))
            throw new InvalidDataException($"Path definition catalog is invalid: {error}.");

        PathDefinitionDocument document = JsonSerializer.Deserialize<PathDefinitionDocument>(json, JsonOptions)
            ?? throw new InvalidDataException("Path definition catalog is empty.");
        if (document.SchemaVersion != 1 ||
            document.BaseCoreSlots is < 1 or > 8 ||
            document.InheritedPassiveLimit is < 1 or > 5 ||
            document.Paths is null ||
            document.Paths.Count != 4)
        {
            throw new InvalidDataException("Path definition catalog has an unsupported schema or limits.");
        }

        foreach (PathDefinition path in document.Paths)
        {
            if (!Enum.TryParse(path.Id, ignoreCase: false, out PathType pathType) ||
                !Enum.IsDefined(pathType) ||
                !Enum.TryParse(path.Core, ignoreCase: false, out CoreType coreType) ||
                !Enum.IsDefined(coreType) ||
                string.IsNullOrWhiteSpace(path.LanguageKey) ||
                !_pathLanguageKeys.TryAdd(pathType, path.LanguageKey))
            {
                throw new InvalidDataException("Path definition catalog contains an invalid or duplicate path.");
            }

            CoreType expectedCore = pathType switch
            {
                PathType.White => CoreType.WhiteCore,
                PathType.Dark => CoreType.DarkCore,
                PathType.Grey => CoreType.GreyCore,
                _ => CoreType.None
            };
            if (coreType != expectedCore)
                throw new InvalidDataException($"Path '{path.Id}' has an unexpected starting core.");

            if (!EnemyStudyCatalog.HasLocalizedText(path.LanguageKey, "es-AR") ||
                !EnemyStudyCatalog.HasLocalizedText(path.LanguageKey, "en-US") ||
                !EnemyStudyCatalog.HasLocalizedText(path.LanguageKey, "pt-BR"))
            {
                throw new InvalidDataException(
                    $"Path definition localization key '{path.LanguageKey}' is missing from a supported locale.");
            }
        }

        if (!_pathLanguageKeys.ContainsKey(PathType.None) ||
            !_pathLanguageKeys.ContainsKey(PathType.White) ||
            !_pathLanguageKeys.ContainsKey(PathType.Dark) ||
            !_pathLanguageKeys.ContainsKey(PathType.Grey))
        {
            throw new InvalidDataException("Path definition catalog must declare None, White, Dark, and Grey.");
        }

        _baseCoreSlots = document.BaseCoreSlots;
        _inheritedPassiveLimit = document.InheritedPassiveLimit;
        MaxCoreSlots = _baseCoreSlots;
        _definitionsValid = true;
    }

    private void LoadPathProgress()
    {
        if (!Godot.FileAccess.FileExists(PathProgressSavePath))
        {
            ResetPathProgress(valid: true);
            EvaluateDecision();
            return;
        }

        using Godot.FileAccess file = Godot.FileAccess.Open(
            PathProgressSavePath,
            Godot.FileAccess.ModeFlags.Read)
            ?? throw new InvalidOperationException("Could not open saved path progress.");
        string json = file.GetAsText();
        if (!JsonSynapseAgent.TryValidateContentJson(json, out string error))
        {
            GD.PushWarning($"[Path_System] Saved path progress failed JSON validation: {error}.");
            ResetPathProgress(valid: false);
            EvaluateDecision();
            return;
        }

        try
        {
            PathProgressData? data = JsonSerializer.Deserialize<PathProgressData>(json, JsonOptions);
            if (data is null || !IsValidProgress(data))
            {
                GD.PushWarning("[Path_System] Saved path progress failed schema or range validation; using a clean state.");
                ResetPathProgress(valid: false);
                EvaluateDecision();
                return;
            }

            CurrentPath = Enum.Parse<PathType>(data.CurrentPath, ignoreCase: false);
            OwnedCores = data.OwnedCores.Select(core => Enum.Parse<CoreType>(core, ignoreCase: false)).ToList();
            InheritedPassives = new List<string>(data.InheritedPassives);
            MaxCoreSlots = Math.Max(0, _baseCoreSlots - (CurrentPath == PathType.None ? 0 : 1));
            _progressValid = true;
        }
        catch (JsonException exception)
        {
            GD.PushWarning($"[Path_System] Could not parse saved path progress: {exception.Message}");
            ResetPathProgress(valid: false);
        }
        catch (ArgumentException exception)
        {
            GD.PushWarning($"[Path_System] Saved path progress contains an invalid enum: {exception.Message}");
            ResetPathProgress(valid: false);
        }

        EvaluateDecision();
    }

    private bool IsValidProgress(PathProgressData data)
    {
        if (data.SchemaVersion != 1 ||
            string.IsNullOrWhiteSpace(data.CurrentPath) ||
            data.OwnedCores is null ||
            data.InheritedPassives is null ||
            !Enum.TryParse(data.CurrentPath, ignoreCase: false, out PathType path) ||
            !Enum.IsDefined(path) ||
            data.OwnedCores.Count > _baseCoreSlots - (path == PathType.None ? 0 : 1) ||
            data.InheritedPassives.Count > _inheritedPassiveLimit)
        {
            return false;
        }

        var cores = new HashSet<CoreType>();
        foreach (string? core in data.OwnedCores)
        {
            if (string.IsNullOrWhiteSpace(core) ||
                !Enum.TryParse(core, ignoreCase: false, out CoreType parsed) ||
                !Enum.IsDefined(parsed) ||
                parsed == CoreType.None ||
                !cores.Add(parsed))
            {
                return false;
            }
        }

        if (path == PathType.White && !cores.Contains(CoreType.WhiteCore) ||
            path == PathType.Dark && !cores.Contains(CoreType.DarkCore) ||
            path == PathType.Grey &&
                (!cores.Contains(CoreType.WhiteCore) || !cores.Contains(CoreType.DarkCore)))
        {
            return false;
        }

        return data.InheritedPassives.All(passive =>
                !string.IsNullOrWhiteSpace(passive) && passive.Length <= 128) &&
            data.InheritedPassives.Distinct(StringComparer.Ordinal).Count() == data.InheritedPassives.Count;
    }

    private void SavePathProgress()
    {
        PathProgressData data = new()
        {
            SchemaVersion = 1,
            CurrentPath = CurrentPath.ToString(),
            OwnedCores = OwnedCores.Select(core => core.ToString()).ToList(),
            InheritedPassives = new List<string>(InheritedPassives)
        };
        string json = JsonSerializer.Serialize(data);

        using Godot.FileAccess file = Godot.FileAccess.Open(
            PathProgressSavePath,
            Godot.FileAccess.ModeFlags.Write)
            ?? throw new InvalidOperationException(
                $"Could not save path progress: {Godot.FileAccess.GetOpenError()}.");
        file.StoreString(json);
        _progressValid = true;
    }

    private void ResetPathProgress(bool valid)
    {
        CurrentPath = PathType.None;
        OwnedCores = new List<CoreType>();
        InheritedPassives = new List<string>();
        MaxCoreSlots = _baseCoreSlots;
        _progressValid = valid;
    }

    private void CheckGreyPathUnlock()
    {
        bool hasWhite = OwnedCores.Contains(CoreType.WhiteCore);
        bool hasDark = OwnedCores.Contains(CoreType.DarkCore);
        if (hasWhite && hasDark && CurrentPath != PathType.Grey)
        {
            CurrentPath = PathType.Grey;
            GD.Print($"[{AgentName}] Grey path unlocked by owning both WhiteCore and DarkCore.");
        }
    }

    private void RecordPathBiasSample(PathDecisionBranch selected)
    {
        for (int index = 0; index < 3; index++)
        {
            PathDecisionBranch branch = (PathDecisionBranch)(index + 1);
            if (selected == branch)
                _biasA[index] = IncrementSaturated(_biasA[index]);
            else
                _biasB[index] = IncrementSaturated(_biasB[index]);
        }
    }

    private static long IncrementSaturated(long value) =>
        value == long.MaxValue ? value : value + 1;

    private void EvaluateDecision()
    {
        CurrentDecision = PathSystemRules.Evaluate(
            _definitionsValid,
            _progressValid,
            CurrentPath,
            OwnedCores.Count,
            MaxCoreSlots,
            new PathBiasSnapshot(
                _biasA[0], _biasB[0],
                _biasA[1], _biasB[1],
                _biasA[2], _biasB[2]));
    }

    private static PathDecisionBranch MapPathToBranch(PathType path) => path switch
    {
        PathType.Dark => PathDecisionBranch.D,
        PathType.Grey => PathDecisionBranch.F,
        _ => PathDecisionBranch.C
    };

    private static PathDecisionBranch MapCoreToBranch(CoreType core) => core switch
    {
        CoreType.DarkCore => PathDecisionBranch.D,
        CoreType.GreyCore => PathDecisionBranch.F,
        _ => PathDecisionBranch.C
    };

    public void ShutdownSynapse() { }

    private sealed class PathDefinitionDocument
    {
        public int SchemaVersion { get; set; }
        public int BaseCoreSlots { get; set; }
        public int InheritedPassiveLimit { get; set; }
        public List<PathDefinition>? Paths { get; set; }
    }

    private sealed class PathDefinition
    {
        public string Id { get; set; } = string.Empty;
        public string Core { get; set; } = string.Empty;
        public string LanguageKey { get; set; } = string.Empty;
    }

    private sealed class PathProgressData
    {
        public int SchemaVersion { get; set; } = 1;
        public string CurrentPath { get; set; } = "None";
        public List<string> OwnedCores { get; set; } = new();
        public List<string> InheritedPassives { get; set; } = new();
    }
}
