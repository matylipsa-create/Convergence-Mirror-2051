using System;
using System.Collections.Generic;
using ConquerOfDarkness;
using Godot;
using ConquerOfDarkness.Data;

namespace ConquerOfDarkness.Equipment;

public enum AegisArchetype
{
    Exodia,
    Nightmare,
    Breeders,
    Reaper,
    Reverso,
    Omnios,
    DarkAeon
}

public readonly record struct CoreProfileDefinition(
    MutagenType Profile,
    string Advantage,
    string Tradeoff,
    float DamageMultiplier,
    float DefenseMultiplier,
    float MobilityMultiplier);

public readonly record struct AegisAutonomyTuning(
    float FollowDistance,
    float RegroupDistance,
    float PilotProtectionRadius,
    float EngageRange);

[GlobalClass]
public partial class AegisCoreSystem : Node
{
    private static readonly IReadOnlyDictionary<MutagenType, CoreProfileDefinition> Profiles =
        new Dictionary<MutagenType, CoreProfileDefinition>
        {
            [MutagenType.BiologicalPilotMirror] = new(
                MutagenType.BiologicalPilotMirror, "Adaptive recovery", "Lower burst output", 0.95f, 1.0f, 1.0f),
            [MutagenType.AegisAiOverclock] = new(
                MutagenType.AegisAiOverclock, "Improved stability", "Higher EVE consumption", 1.0f, 1.05f, 0.95f),
            [MutagenType.NightmareMutagen] = new(
                MutagenType.NightmareMutagen, "Reduced targeting exposure", "Lower durability", 0.95f, 0.9f, 1.05f),
            [MutagenType.BreedersMutagen] = new(
                MutagenType.BreedersMutagen, "Improved area control", "Lower burst output", 0.9f, 1.0f, 1.0f),
            [MutagenType.ReaperMutagen] = new(
                MutagenType.ReaperMutagen, "Improved close-range pressure", "Lower ranged stability", 1.05f, 0.95f, 0.95f),
            [MutagenType.ReversoMutagen] = new(
                MutagenType.ReversoMutagen, "Improved displacement resistance", "Lower sustained output", 0.9f, 1.05f, 0.95f),
            [MutagenType.OmniosMutagen] = new(
                MutagenType.OmniosMutagen, "Balanced endgame resonance", "Higher ability cost", 1.05f, 0.95f, 1.0f)
        };

    public AegisArchetype Archetype { get; private set; } = AegisArchetype.Exodia;
    public MutagenType CoreProfile { get; private set; } = MutagenType.BiologicalPilotMirror;
    public CoreProfileDefinition CurrentProfile => GetProfile(CoreProfile);
    public AegisAutonomyTuning AutonomyTuning => CoreProfile switch
    {
        MutagenType.BiologicalPilotMirror => new(4.5f, 16.0f, 14.0f, 18.0f),
        MutagenType.AegisAiOverclock => new(3.5f, 14.0f, 11.0f, 30.0f),
        MutagenType.NightmareMutagen => new(5.0f, 18.0f, 16.0f, 24.0f),
        MutagenType.BreedersMutagen => new(6.0f, 20.0f, 18.0f, 20.0f),
        MutagenType.ReaperMutagen => new(4.0f, 16.0f, 12.0f, 17.0f),
        MutagenType.ReversoMutagen => new(4.5f, 18.0f, 16.0f, 23.0f),
        MutagenType.OmniosMutagen => new(4.0f, 14.0f, 12.0f, 26.0f),
        _ => throw new ArgumentOutOfRangeException(nameof(CoreProfile), CoreProfile, "Unknown Core profile.")
    };

    public static IReadOnlyCollection<MutagenType> AvailableProfiles =>
        (IReadOnlyCollection<MutagenType>)Profiles.Keys;

    public bool TrySetArchetype(AegisArchetype archetype)
    {
        if (!Enum.IsDefined(archetype))
            return false;

        Archetype = archetype;
        return true;
    }

    public bool TrySetCoreProfile(MutagenType profile)
    {
        if (!Profiles.ContainsKey(profile))
            return false;

        CoreProfile = profile;
        return true;
    }

    public void LoadProgress(PlayerProgressData progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        progress.Validate();
        Archetype = progress.AegisArchetype;
        CoreProfile = progress.CoreMutagenProfile;
    }

    public void SaveProgress(PlayerProgressData progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        progress.AegisArchetype = Archetype;
        progress.CoreMutagenProfile = CoreProfile;
        progress.MutagenType = CoreProfile;
        progress.Validate();
    }

    public static CoreProfileDefinition GetProfile(MutagenType profile) =>
        Profiles.TryGetValue(profile, out CoreProfileDefinition definition)
            ? definition
            : throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unknown Core profile.");

    public float GetGambitPriorityModifier(GambitAction action) =>
        (CoreProfile, action) switch
        {
            (MutagenType.BiologicalPilotMirror, GambitAction.AegisDefendPilot) => 1.5f,
            (MutagenType.AegisAiOverclock, GambitAction.AegisEngageThreat) => 2.0f,
            (MutagenType.NightmareMutagen, GambitAction.AegisEngageThreat) => 1.0f,
            (MutagenType.BreedersMutagen, GambitAction.AegisDefendPilot) => 0.5f,
            (MutagenType.ReaperMutagen, GambitAction.AegisEngageThreat) => 1.5f,
            (MutagenType.ReversoMutagen, GambitAction.AegisRegroup) => 1.0f,
            (MutagenType.OmniosMutagen, GambitAction.AegisEngageThreat) => 1.0f,
            _ => 0.0f
        };
}
