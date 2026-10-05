using System;
using System.Linq;
using Godot;

namespace ConquerOfDarkness;

public partial class CampaignSystemTestRunner : Node
{
    private int _failures;
    private CampaignDirector? _campaign;
    private string _savePath = string.Empty;
    private string _latestMissionReport = string.Empty;

    public override void _Ready()
    {
        _savePath = $"user://campaign-test-{OS.GetProcessId()}.json";
        _campaign = CampaignDirector.Instance;
        if (_campaign is null)
        {
            _campaign = new CampaignDirector { SavePath = _savePath };
            AddChild(_campaign);
        }
        else
        {
            _campaign.SavePath = _savePath;
            Error setupResult = _campaign.StartNewCampaign();
            if (setupResult != Error.Ok)
            {
                throw new InvalidOperationException(
                    $"Could not reset campaign state for tests: {setupResult}.");
            }
        }

        RunTest("Story campaign starts with a four-member squad", TestFourMemberSquad);
        RunTest("Mission completion exports faction metrics, casualties, and loot", TestMissionReportJson);
        RunTest("Casualties permanently affect morale and recruitment", TestCasualtyAndRecruitment);
        RunTest("Director JSON clamps modifiers and rejects malformed responses", TestDirectorResponse);
        RunTest("Loadout persists and campaign JSON rehydrates", TestPersistenceAndSynchronization);

        GD.Print($"Campaign system tests: {5 - _failures}/5 passed.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    public override void _ExitTree()
    {
        string absolutePath = ProjectSettings.GlobalizePath(_savePath);
        if (FileAccess.FileExists(absolutePath))
        {
            DirAccess.RemoveAbsolute(absolutePath);
        }
    }

    private void TestFourMemberSquad()
    {
        CampaignDirector campaign = RequireCampaign();
        Assert(campaign.ActiveSquadSize == 4, "Starting active squad should contain four members.");
        Assert(campaign.Roster.Count == 4, "Starting roster should contain four members.");
        Assert(
            campaign.Roster[0].Role == "Leader",
            "The first squad slot should be assigned to the leader.");
    }

    private void TestMissionReportJson()
    {
        CampaignDirector campaign = RequireCampaign();
        campaign.MissionCompleted += report => _latestMissionReport = report;
        Error result = campaign.CompleteMission(
            "Tokyo",
            "Shinjuku",
            new Godot.Collections.Dictionary
            {
                ["liberation"] = 0.8f,
                ["regional_resistance"] = 0.65f,
                ["resources_secured"] = 0.4f,
                ["civilians_rescued"] = 12
            },
            new Godot.Collections.Array<string> { "medical_supplies", "radio_parts" },
            new Godot.Collections.Array<string>());
        Assert(result == Error.Ok, $"Mission completion failed: {result}.");
        Assert(campaign.MissionNumber == 1, "Mission counter should advance.");
        Assert(campaign.CurrentRegion == "Tokyo", "Campaign region did not update.");

        Variant parsed = Json.ParseString(_latestMissionReport);
        Assert(parsed.VariantType == Variant.Type.Dictionary, "Mission report was not valid JSON.");
        Godot.Collections.Dictionary report = parsed.AsGodotDictionary();
        Assert(
            report.TryGetValue("type", out Variant type) &&
            type.AsString() == "mission_completion",
            "Mission report type is missing.");
        Assert(report.ContainsKey("faction_metrics"), "Mission report omitted faction metrics.");
        Assert(report.ContainsKey("casualties"), "Mission report omitted casualties.");
        Assert(
            report.TryGetValue("loot", out Variant loot) &&
            loot.AsGodotArray().Count == 2,
            "Mission report did not include secured loot.");
    }

    private void TestCasualtyAndRecruitment()
    {
        CampaignDirector campaign = RequireCampaign();
        float moraleBeforeCasualty = campaign.Morale;
        Error missionResult = campaign.CompleteMission(
            "Tokyo",
            "Shibuya",
            new Godot.Collections.Dictionary
            {
                ["liberation"] = 0.0f,
                ["regional_resistance"] = 0.5f,
                ["resources_secured"] = 0.5f
            },
            new Godot.Collections.Array<string>(),
            new Godot.Collections.Array<string> { "squad_2", "squad_2" });
        Assert(missionResult == Error.Ok, $"Casualty mission failed: {missionResult}.");
        Assert(campaign.ActiveSquadSize == 3, "KIA operator remained on the active roster.");
        Assert(
            campaign.Roster[1].DiedOnMission == 2,
            "Casualty record did not persist the operation number.");
        Assert(campaign.Morale < moraleBeforeCasualty, "A casualty did not reduce shelter morale.");

        string availableRecruit = campaign.AvailableRecruits[0];
        Assert(campaign.Recruit(availableRecruit) == Error.Ok, "Vacancy recruitment failed.");
        Assert(campaign.ActiveSquadSize == 4, "Recruitment did not restore four active slots.");
        Assert(
            !campaign.Roster[1].IsActive,
            "Recruitment reused the deceased operator's permanent record.");

        string recruitAtCapacity = campaign.AvailableRecruits[0];
        int availableCountAtCapacity = campaign.AvailableRecruits.Count;
        Assert(
            campaign.Recruit(recruitAtCapacity) == Error.InvalidParameter,
            "Recruitment should fail when all four squad slots are active.");
        Assert(
            campaign.AvailableRecruits.Count == availableCountAtCapacity &&
            campaign.AvailableRecruits.Contains(recruitAtCapacity),
            "A failed full-squad recruitment removed a recruit from the pool.");
    }

    private void TestDirectorResponse()
    {
        CampaignDirector campaign = RequireCampaign();
        Error result = campaign.ApplyDirectorResponse(
            """{"enemy_aggression":1.4,"resource_scarcity":-0.3,"regional_resistance":0.7}""");
        Assert(result == Error.Ok, $"Valid director response failed: {result}.");
        AssertEqual(1.0f, campaign.EnemyAggression, "Upper-clamped enemy aggression");
        AssertEqual(0.0f, campaign.ResourceScarcity, "Lower-clamped resource scarcity");
        AssertEqual(0.7f, campaign.RegionalResistance, "Regional resistance");

        Error malformed = campaign.ApplyDirectorResponse("""{"enemy_aggression":""");
        Assert(malformed != Error.Ok, "Malformed director JSON was accepted.");
        AssertEqual(1.0f, campaign.EnemyAggression, "Modifier after malformed JSON");
    }

    private void TestPersistenceAndSynchronization()
    {
        CampaignDirector campaign = RequireCampaign();
        CampaignSquadMember activeMember = campaign.Roster.FirstOrDefault(member =>
            member.IsActive && member.Role == "Leader") ??
            throw new InvalidOperationException("Active leader was not found.");
        Error kitResult = campaign.CustomizeLoadout(
            activeMember.Id,
            "Suppressor",
            "Recon scanner");
        Assert(kitResult == Error.Ok, $"Loadout customization failed: {kitResult}.");
        Assert(FileAccess.FileExists(_savePath), "Campaign state was not saved to disk.");

        using FileAccess? file = FileAccess.Open(_savePath, FileAccess.ModeFlags.Read);
        Assert(file is not null, "Campaign save could not be reopened.");
        string persistedJson = file!.GetAsText();
        Assert(
            persistedJson.Contains("Suppressor", StringComparison.Ordinal),
            "Persisted campaign omitted the selected weapon part.");

        string networkSnapshot = campaign.ExportStateJson();
        Assert(
            campaign.ApplySynchronizedState(networkSnapshot) == Error.Ok,
            "Authoritative campaign snapshot could not be rehydrated.");
        CampaignSquadMember restoredLeader = campaign.Roster.FirstOrDefault(member =>
            member.Id == activeMember.Id) ??
            throw new InvalidOperationException("Synchronized leader was missing.");
        Assert(
            restoredLeader.WeaponPart == "Suppressor" &&
            restoredLeader.Gadget == "Recon scanner",
            "Synchronized loadout differed from the saved kit.");
        Assert(campaign.MissionNumber == 2, "Mission progress was lost during synchronization.");
    }

    private CampaignDirector RequireCampaign()
    {
        return _campaign ??
            throw new InvalidOperationException("CampaignDirector was not initialized.");
    }

    private void RunTest(string name, Action test)
    {
        try
        {
            test();
            GD.Print($"PASS: {name}");
        }
        catch (Exception exception)
        {
            _failures++;
            GD.PushError($"FAIL: {name}: {exception.Message}");
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void AssertEqual(float expected, float actual, string description)
    {
        if (Mathf.Abs(expected - actual) > 0.0001f)
        {
            throw new InvalidOperationException(
                $"{description}: expected {expected}, got {actual}.");
        }
    }
}
