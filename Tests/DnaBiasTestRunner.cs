using System;
using System.Text.Json;
using Godot;

namespace ConquerOfDarkness;

public partial class DnaBiasTestRunner : Node
{
    public override void _Ready()
    {
        try
        {
            TestPopulationProfilesLoadFromJson();
            TestMasterDataLoad();
            TestWorldStateBackupRecovery();
            TestBiasEffects();
            TestConditionalMutationAndFractureEffects();
            GD.Print("DNA bias and master data tests: PASS; assertions=37.");
            GetTree().Quit(0);
        }
        catch (Exception exception)
        {
            GD.PushError($"DNA bias tests: FAIL; {exception}");
            GetTree().Quit(1);
        }
    }

    private static void TestPopulationProfilesLoadFromJson()
    {
        NpcPopulationCatalog catalog = NpcPopulationCatalog.LoadDefault();
        Assert(catalog.TryGetProfile("NPC_OPT_RATTRAP", out NpcPopulationProfile? operatorProfile),
            "Rattrap profile was not loaded case-insensitively.");
        Assert(operatorProfile?.DnaProfile is { Biases.Count: 3 },
            "Rattrap DNA biases were not loaded from the population JSON.");
        Assert(catalog.TryGetProfile("npc_civ_settler", out NpcPopulationProfile? civilianProfile) &&
            civilianProfile?.Role == "Refugee Specialist / Scavenger" &&
            civilianProfile.DnaProfile is not null,
            "Civilian DNA profile was not loaded from the population JSON.");
        Assert(catalog.TryApplyDnaBiases("npc_civ_settler", new OperatorStats()),
            "Civilian DNA profile could not be applied through the population catalog.");
        Assert(NpcPopulationCatalog.Load("res://Data/NPCs/npc_types.json")
            .TryGetProfile("rattrap", out _),
            "Legacy npcTypes profile format is no longer supported.");
    }

    private static void TestBiasEffects()
    {
        var stats = new OperatorStats
        {
            MaxHealth = 100.0f,
            MovementSpeed = 5.0f,
            AdrenalineRechargeRate = 1.0f,
            MentalTraumaResistance = 1.0f,
            CurrentMentalStability = 1.0f,
            IsFractured = true
        };
        var dna = new DnaProfile
        {
            RadiationResistance = 0.2f,
            QuantumStability = 0.75f,
            SynapticDegenerationRisk = 0.1f,
            Biases =
            [
                "Hyper-Adrenocortical",
                "CERN Pulse Immunity",
                "Dissociative Propensity",
                "Mitochondrial Optimization",
                "CRISPR-V Augmented",
                "Organic Heavy Metal Tolerance"
            ]
        };

        DnaBiasEvaluator.ApplyBiases(stats, dna);

        AssertNear(5.0f * 1.2f, stats.MovementSpeed, "movement speed");
        AssertNear(1.15f, stats.AdrenalineRechargeRate, "adrenaline recharge");
        AssertNear(0.9f, stats.MentalTraumaResistance, "mental trauma resistance");
        AssertNear(0.5f, stats.QuantumDamageResistance, "quantum resistance");
        AssertNear(0.5f, stats.BreachDamageResistance, "breach resistance");
        AssertNear(1.35f, stats.ImaginaryTransitionRate, "imaginary transition rate");
        AssertNear(0.25f, stats.CriticalChanceWhenFractured, "fractured critical chance");
        AssertNear(130.0f, stats.MaxHealth, "mitochondrial max health");
        AssertNear(1.3f, stats.PassiveRegenerationPerSecond, "passive regeneration");
        AssertNear(1.1f, stats.CraftingSpeed, "crafting speed");
        AssertNear(0.2f, stats.RadiationResistance, "radiation resistance");
        Assert(stats.IsBiologicalToxinImmune, "CRISPR-V toxin immunity was not applied.");
        Assert(stats.IsRadiationPoisoningImmuneInTerrestrialRuins,
            "Heavy metal tolerance was not applied.");
        AssertNear(0.35f, stats.VisualInstabilityFactor, "DNA visual instability");
    }

    private static void TestWorldStateBackupRecovery()
    {
        string userPath =
            $"user://world_state_recovery_{OS.GetProcessId()}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.json";
        string backupPath = $"{userPath}.bak";
        string temporaryPath = $"{userPath}.recovery.tmp";
        try
        {
            WriteText(userPath, "{ malformed primary");
            WriteText(backupPath, JsonSerializer.Serialize(new WorldStateLedger()));
            WorldStateLedger recovered = WorldStateLedger.LoadRecoverable(
                userPath,
                "res://Data/Save/world_state_ledger.json");
            Assert(recovered.ResolvedBreaches.Count == 0,
                "Recovered world state unexpectedly contained resolved breaches.");
            Assert(Godot.FileAccess.FileExists(userPath),
                "Valid world-state backup was not restored as the primary file.");
        }
        finally
        {
            RemoveFile(userPath);
            RemoveFile(backupPath);
            RemoveFile(temporaryPath);
            string filePrefix = System.IO.Path.GetFileName(userPath) + ".corrupt.";
            DirAccess? directory = DirAccess.Open("user://");
            if (directory is not null)
            {
                foreach (string fileName in directory.GetFiles())
                {
                    if (fileName.StartsWith(filePrefix, StringComparison.Ordinal))
                        RemoveFile($"user://{fileName}");
                }
            }
        }
    }

    private static void WriteText(string path, string value)
    {
        using Godot.FileAccess? file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Write);
        if (file is null)
            throw new InvalidOperationException($"Could not create test file '{path}'.");
        file.StoreString(value);
        file.Flush();
        if (file.GetError() != Error.Ok)
            throw new InvalidOperationException($"Could not write test file '{path}'.");
    }

    private static void RemoveFile(string path)
    {
        if (Godot.FileAccess.FileExists(path) &&
            DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path)) != Error.Ok)
        {
            throw new InvalidOperationException($"Could not remove test file '{path}'.");
        }
    }

    private static void TestMasterDataLoad()
    {
        var loader = new DataMasterLoader();
        loader.LoadAllGameSystems();

        Assert(loader.Aberrations.TryGet("enemy_piderjoke", out AberrationProfile? piderjoke) &&
            piderjoke?.BaseStats.MaxHealth == 450.0f,
            "PiderJoke stats were not loaded.");
        Assert(loader.Aberrations.TryGet("enemy_smile_vamp", out AberrationProfile? smileVamp) &&
            smileVamp?.Dimensions?.WingspanMeters == 6.0f,
            "Smile Vamp dimensions were not loaded.");
        Assert(loader.Continent.CampaignNodes[0].SpawnTable.ElitesOrBosses[0] == "enemy_piderjoke",
            "Mandatory campaign node spawn data was not loaded.");
        Assert(loader.Population.TryGetProfile("npc_opt_rattrap", out NpcPopulationProfile? rattrap) &&
            rattrap?.Name == "Alex Sanderson",
            "Population identity data was not loaded.");
        AssertNear(0.385f, rattrap!.MentalState!.NormalizedStability, "population stability normalization");
        AssertNear(0.88f, rattrap.DnaProfile!.RadiationResistance, "population DNA resistance");
        Assert(loader.GetActiveSubBreaches(
            new DateTimeOffset(2026, 10, 10, 4, 23, 16, TimeSpan.Zero)).Count == 1,
            "UTC sub-breach expiry was not evaluated correctly.");
        Assert(loader.WorldState.WorldMetrics.TotalLootPoints == 14250,
            "World state ledger metrics were not loaded.");

        WorldStateLedger ledger = loader.WorldState.CreateCopy();
        Assert(ledger.TryPurchaseShelterProduction("foam_shield", loader.Continent.TerrestrialShelter),
            "Shelter production purchase was rejected with sufficient loot.");
        Assert(ledger.WorldMetrics.TotalLootPoints == 14000 &&
            ledger.ShelterInventory["foam_shield"] == 1,
            "Shelter production did not debit loot and add the crafted item.");
        DynamicSubBreach subBreach = loader.Continent.DynamicSubBreaches.Nodes[0];
        Assert(ledger.RecordSubBreachCollapse(subBreach),
            "Sub-breach collapse was not recorded.");
        Assert(ledger.WorldMetrics.HqStability == 95.0f &&
            ledger.ActiveBreachesCollapsedCount == 4 &&
            ledger.PermanentlyLockedSubBreaches.Contains(subBreach.SubBreachId),
            "Sub-breach collapse penalty or permanent lock was not applied.");
        Assert(!ledger.RecordSubBreachCollapse(subBreach),
            "A resolved sub-breach was recorded as collapsed more than once.");
    }

    private static void TestConditionalMutationAndFractureEffects()
    {
        var stats = new OperatorStats
        {
            MaxHealth = 100.0f,
            CurrentMentalStability = 0.15f
        };
        var dna = new DnaProfile
        {
            QuantumStability = 1.0f,
            Biases = ["Spontaneous Cell Mutation", "Dissociative Propensity"]
        };

        DnaBiasEvaluator.ApplyBiases(stats, dna);
        AssertNear(85.0f, stats.MaxHealth, "maximum spontaneous mutation health loss");
        AssertNear(0.25f, stats.VisualJitterFactor, "spontaneous mutation jitter");
        AssertNear(0.25f, stats.VisualInstabilityFactor, "conditional visual instability");

        var stableStats = new OperatorStats { MaxHealth = 100.0f };
        DnaBiasEvaluator.ApplyBiases(stableStats, dna);
        AssertNear(100.0f, stableStats.MaxHealth, "stable spontaneous mutation health");
        AssertNear(0.0f, stableStats.VisualJitterFactor, "stable spontaneous mutation jitter");
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void AssertNear(float expected, float actual, string label)
    {
        if (MathF.Abs(expected - actual) > 0.0001f)
        {
            throw new InvalidOperationException(
                $"{label} expected {expected}, received {actual}.");
        }
    }
}
