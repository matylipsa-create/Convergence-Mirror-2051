using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Convergence.Binders;
using Godot;
using GodotFileAccess = Godot.FileAccess;

namespace ConquerOfDarkness;

public enum EnemyStudyBranch : byte
{
    None,
    C,
    D,
    F
}

public enum EnemyStudyRule : byte
{
    None,
    MissingProfile,
    MissingMovementProfile,
    MissingLanguage,
    InsufficientObservations,
    BiasDominance,
    DefaultRoute
}

public readonly record struct EnemyStudyBiasSnapshot(
    long BranchCA,
    long BranchCB,
    long BranchDA,
    long BranchDB,
    long BranchFA,
    long BranchFB);

public readonly record struct EnemyStudyDecision(
    bool HasStudyProfile,
    bool HasMovementProfile,
    bool HasStudyObservation,
    bool HasLanguageMapping,
    bool IsBiasThresholdMet,
    EnemyStudyBranch SelectedBranch,
    EnemyStudyRule AppliedRule,
    EnemyStudyBranch BiasWinner,
    double BiasShare,
    double BiasMargin);

public sealed record EnemyStudyProfile(
    string MovementProfile,
    string RouteC,
    string RouteD,
    string RouteF,
    string BehaviorKey,
    string LanguageKey,
    int RequiredObservations)
{
    public string GetRoute(EnemyStudyBranch branch) => branch switch
    {
        EnemyStudyBranch.D => RouteD,
        EnemyStudyBranch.F => RouteF,
        _ => RouteC
    };
}

public static class EnemyStudyRules
{
    public const double BiasThreshold = 0.60;

    public static EnemyStudyDecision Evaluate(
        bool hasStudyProfile,
        bool hasMovementProfile,
        bool hasStudyObservation,
        bool hasLanguageMapping,
        in EnemyStudyBiasSnapshot bias)
    {
        ValidateBias(bias);

        BiasScore winner = default;
        SelectGreaterShare(GetBias(bias.BranchCA, bias.BranchCB, EnemyStudyBranch.C), ref winner);
        SelectGreaterShare(GetBias(bias.BranchDA, bias.BranchDB, EnemyStudyBranch.D), ref winner);
        SelectGreaterShare(GetBias(bias.BranchFA, bias.BranchFB, EnemyStudyBranch.F), ref winner);
        bool qualifiedBias = hasStudyObservation && winner.IsQualified;

        EnemyStudyBranch branch;
        EnemyStudyRule rule;
        if (!hasStudyProfile)
        {
            branch = EnemyStudyBranch.F;
            rule = EnemyStudyRule.MissingProfile;
        }
        else if (!hasMovementProfile)
        {
            branch = EnemyStudyBranch.F;
            rule = EnemyStudyRule.MissingMovementProfile;
        }
        else if (!hasLanguageMapping)
        {
            branch = EnemyStudyBranch.D;
            rule = EnemyStudyRule.MissingLanguage;
        }
        else if (!hasStudyObservation)
        {
            branch = EnemyStudyBranch.C;
            rule = EnemyStudyRule.InsufficientObservations;
        }
        else if (qualifiedBias)
        {
            branch = winner.Branch;
            rule = EnemyStudyRule.BiasDominance;
        }
        else
        {
            branch = EnemyStudyBranch.C;
            rule = EnemyStudyRule.DefaultRoute;
        }

        return new EnemyStudyDecision(
            hasStudyProfile,
            hasMovementProfile,
            hasStudyObservation,
            hasLanguageMapping,
            qualifiedBias,
            branch,
            rule,
            qualifiedBias ? winner.Branch : EnemyStudyBranch.None,
            qualifiedBias ? winner.Share : 0.0,
            qualifiedBias ? winner.Margin : double.NegativeInfinity);
    }

    private static BiasScore GetBias(long a, long b, EnemyStudyBranch branch)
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

    private static void ValidateBias(in EnemyStudyBiasSnapshot bias)
    {
        if (bias.BranchCA < 0 || bias.BranchCB < 0 ||
            bias.BranchDA < 0 || bias.BranchDB < 0 ||
            bias.BranchFA < 0 || bias.BranchFB < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(bias));
        }
    }

    private readonly record struct BiasScore(
        EnemyStudyBranch Branch,
        double Share,
        double Margin,
        bool IsQualified);
}

public static class EnemyStudyCatalog
{
    private const string CatalogPath = "res://Data/Enemies/enemy_study_profiles.json";
    private static readonly Lazy<IReadOnlyDictionary<string, EnemyStudyProfile>> Profiles =
        new(LoadProfiles);

    public static int ProfileCount => Profiles.Value.Count;

    public static EnemyStudyProfile Get(string movementProfile)
    {
        if (string.IsNullOrWhiteSpace(movementProfile))
            throw new ArgumentException("Movement profile id cannot be empty.", nameof(movementProfile));

        return Profiles.Value.TryGetValue(movementProfile, out EnemyStudyProfile? profile)
            ? profile
            : throw new KeyNotFoundException(
                $"Enemy study profile for movement profile '{movementProfile}' is not defined.");
    }

    public static bool TryGet(string movementProfile, out EnemyStudyProfile? profile)
    {
        if (string.IsNullOrWhiteSpace(movementProfile))
            throw new ArgumentException("Movement profile id cannot be empty.", nameof(movementProfile));

        return Profiles.Value.TryGetValue(movementProfile, out profile);
    }

    public static string GetLocalizedText(string key, string? locale = null) =>
        GameLanguageCatalog.GetText(key, locale);

    public static bool HasLocalizedText(string key, string? locale = null) =>
        GameLanguageCatalog.HasText(key, locale);

    private static IReadOnlyDictionary<string, EnemyStudyProfile> LoadProfiles()
    {
        string json = ReadJson(CatalogPath);
        if (!JsonSynapseAgent.TryValidateContentJson(json, out string error))
            throw new InvalidDataException($"Enemy study catalog '{CatalogPath}' is invalid: {error}.");

        StudyDocument document = JsonSerializer.Deserialize<StudyDocument>(json, JsonOptions)
            ?? throw new InvalidDataException($"Enemy study catalog '{CatalogPath}' is empty.");
        if (document.SchemaVersion != 1 || document.Profiles is null || document.Profiles.Count != 5)
            throw new InvalidDataException("Enemy study catalog must be schema version 1 with five profiles.");

        var profiles = new Dictionary<string, EnemyStudyProfile>(StringComparer.OrdinalIgnoreCase);
        foreach (StudyProfileDocument profile in document.Profiles)
        {
            if (string.IsNullOrWhiteSpace(profile.MovementProfile) ||
                !IsValidRoute(profile.RouteC) ||
                !IsValidRoute(profile.RouteD) ||
                !IsValidRoute(profile.RouteF) ||
                string.IsNullOrWhiteSpace(profile.BehaviorKey) ||
                string.IsNullOrWhiteSpace(profile.LanguageKey) ||
                profile.RequiredObservations is < 1 or > 20)
            {
                throw new InvalidDataException("Enemy study profile contains invalid route, language, or observation data.");
            }

            _ = MovementProfileCatalog.Get(profile.MovementProfile);
            var studyProfile = new EnemyStudyProfile(
                profile.MovementProfile,
                profile.RouteC,
                profile.RouteD,
                profile.RouteF,
                profile.BehaviorKey,
                profile.LanguageKey,
                profile.RequiredObservations);
            if (!profiles.TryAdd(studyProfile.MovementProfile, studyProfile))
                throw new InvalidDataException(
                    $"Enemy study catalog contains duplicate movement profile '{studyProfile.MovementProfile}'.");
        }

        string[] requiredKeys = profiles.Values
            .SelectMany(profile => new[] { profile.BehaviorKey, profile.LanguageKey })
            .Concat(new[] { "path.none", "path.white", "path.dark", "path.grey" })
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        GameLanguageCatalog.ValidateRequiredKeys(requiredKeys);
        return profiles;
    }

    private static string ReadJson(string path)
    {
        if (!GodotFileAccess.FileExists(path))
            throw new FileNotFoundException($"Content JSON was not found: '{path}'.");
        return GodotFileAccess.GetFileAsString(path);
    }

    private static bool IsValidRoute(string route) =>
        route is "direct" or "circle" or "flank" or "feint" or "guard" or "scatter" or "surround";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed class StudyDocument
    {
        public int SchemaVersion { get; set; }
        public List<StudyProfileDocument>? Profiles { get; set; }
    }

    private sealed class StudyProfileDocument
    {
        public string MovementProfile { get; set; } = string.Empty;
        public string RouteC { get; set; } = string.Empty;
        public string RouteD { get; set; } = string.Empty;
        public string RouteF { get; set; } = string.Empty;
        public string BehaviorKey { get; set; } = string.Empty;
        public string LanguageKey { get; set; } = string.Empty;
        public int RequiredObservations { get; set; }
    }
}

public static class GameLanguageCatalog
{
    private static readonly string[] LocaleCodes = { "es-AR", "en-US", "pt-BR" };
    private static readonly Lazy<IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> Locales =
        new(LoadLocales);

    public static string GetText(string key, string? locale = null)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Localization key cannot be empty.", nameof(key));

        string localeCode = NormalizeLocale(locale ?? TranslationServer.GetLocale());
        if (!Locales.Value.TryGetValue(localeCode, out IReadOnlyDictionary<string, string>? strings))
            strings = Locales.Value["es-AR"];
        return strings.TryGetValue(key, out string? value)
            ? value
            : throw new KeyNotFoundException($"Localization key '{key}' is not defined for '{localeCode}'.");
    }

    public static bool HasText(string key, string? locale = null)
    {
        string localeCode = NormalizeLocale(locale ?? TranslationServer.GetLocale());
        return Locales.Value.TryGetValue(localeCode, out IReadOnlyDictionary<string, string>? strings) &&
            strings.ContainsKey(key);
    }

    public static void ValidateRequiredKeys(IEnumerable<string> keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        foreach ((string locale, IReadOnlyDictionary<string, string> strings) in Locales.Value)
        {
            foreach (string key in keys)
            {
                if (!strings.ContainsKey(key))
                    throw new InvalidDataException(
                        $"Localization key '{key}' is missing from locale '{locale}'.");
            }
        }
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LoadLocales()
    {
        var locales = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (string locale in LocaleCodes)
        {
            string path = $"res://Data/Localization/{locale}.json";
            if (!GodotFileAccess.FileExists(path))
                throw new FileNotFoundException($"Localization catalog was not found: '{path}'.");
            string json = GodotFileAccess.GetFileAsString(path);
            if (!JsonSynapseAgent.TryValidateContentJson(json, out string error))
                throw new InvalidDataException($"Localization catalog '{path}' is invalid: {error}.");

            LocaleDocument document = JsonSerializer.Deserialize<LocaleDocument>(json, LocaleJsonOptions)
                ?? throw new InvalidDataException($"Localization catalog '{path}' is empty.");
            if (!string.Equals(document.Locale, locale, StringComparison.Ordinal) ||
                document.Strings is null ||
                document.Strings.Count == 0)
            {
                throw new InvalidDataException($"Localization catalog '{path}' has invalid locale or strings.");
            }

            locales.Add(locale, document.Strings);
        }

        return locales;
    }

    private static string NormalizeLocale(string locale) => locale.Replace('_', '-');

    private static readonly JsonSerializerOptions LocaleJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    private sealed class LocaleDocument
    {
        public string Locale { get; set; } = string.Empty;
        public Dictionary<string, string>? Strings { get; set; }
    }
}
