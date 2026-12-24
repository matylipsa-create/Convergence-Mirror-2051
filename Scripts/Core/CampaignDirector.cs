using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ConquerOfDarkness.Campaign;
using ConquerOfDarkness.Narrative;
using ConquerOfDarkness.Social;
using ConquerOfDarkness.World;
using ConquerOfDarkness.Core;
using Convergence.Systems;
using Godot;
using Sinerys.Core.Persistence;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class CampaignDirector : Node
{
    private const int PayloadVersion = 1;
    private const int MaximumMissionHistory = 20;

    [Signal]
    public delegate void CampaignStateChangedEventHandler(string stateJson);

    [Signal]
    public delegate void MissionCompletedEventHandler(string missionReportJson);

    [Signal]
    public delegate void CampaignErrorEventHandler(string message);

    [Export]
    public string SavePath { get; set; } = "user://campaign_state.json";

    private static readonly string[] StartingCallsigns =
        { "Vega", "Rook", "Mako", "Sable" };
    private static readonly string[] RecruitmentPool =
        { "Anka", "Idris", "Mei", "Tomas", "Sol" };

    private readonly List<CampaignSquadMember> _roster = new();
    private readonly List<string> _missionHistory = new();
    private readonly List<string> _availableRecruits = new(RecruitmentPool);
    private static CampaignDirector? _instance;
    private const string WorldEventBossId = "world_boss:mirror_horde";
    private int _nextRecruitId = 1;
    private int _missionNumber;
    private readonly WorldEventScheduler _worldEventScheduler = new();
    private SaveManager? _saveManager;
    private Timer? _worldBossScheduleTimer;
    private long _announcedWorldBossTargetUnixSeconds;

    public static CampaignDirector? Instance => _instance;

    public float Morale { get; private set; } = 0.75f;
    public float EnemyAggression { get; private set; } = 0.5f;
    public float ResourceScarcity { get; private set; } = 0.35f;
    public float RegionalResistance { get; private set; } = 0.5f;
    public string CurrentRegion { get; private set; } = "Mar del Plata";
    public string CurrentCityBlock { get; private set; } = "Puerto";
    public int MissionNumber => _missionNumber;
    public int ActiveSquadSize => _roster.FindAll(member => member.IsActive).Count;
    public IReadOnlyList<CampaignSquadMember> Roster => _roster;
    public IReadOnlyList<string> AvailableRecruits => _availableRecruits;
    public IReadOnlyList<string> MissionHistory => _missionHistory;
    public InBattleCrafting BattleCrafting { get; } = new();
    public SalvageAndWorkshop Workshop { get; } = new();
    public MissionInsertionManager InsertionManager { get; } = new();
    public TeamSynergyManager SynergyManager { get; } = new();
    public FactionTrustMatrix FactionTrust { get; } = new();
    public CampaignJsonBridge Bridge { get; } = new();
    public NGPlusShop NGPlusShop { get; } = new();
    public RadioCodecManager RadioCodec { get; private set; } = new();
    public CampRecruitmentAndTrainingDirector RecruitmentDirector { get; private set; } = new();
    public RegionalMutatorRegistry RegionalMutatorRegistry { get; private set; } = new();
    public FactionConsequencesResolver FactionConsequences { get; private set; } = new();
    public SubsystemLoader RuntimeModules { get; }
    public SubsystemStateManager RuntimeState { get; } = new();
    public SubsystemTransitionManager TransitionManager { get; private set; }

    public CampaignDirector()
    {
        RuntimeModules = new SubsystemLoader(this);
        TransitionManager = new SubsystemTransitionManager(RuntimeModules, RuntimeState);
    }

    public override void _EnterTree()
    {
        if (_instance is not null && _instance != this)
        {
            throw new InvalidOperationException("Only one CampaignDirector may be active.");
        }

        _instance = this;
    }

    public override void _Ready()
    {
        AddToGroup("CampaignDirector");
        if (!HasNode("SubsystemTransitionManager"))
        {
            AddChild(TransitionManager);
            TransitionManager.Name = "SubsystemTransitionManager";
        }

        if (!HasNode("RadioCodecManager"))
        {
            AddChild(RadioCodec);
            RadioCodec.Name = "RadioCodecManager";
        }

        if (!HasNode("CampRecruitmentAndTrainingDirector"))
        {
            AddChild(RecruitmentDirector);
            RecruitmentDirector.Name = "CampRecruitmentAndTrainingDirector";
        }

        if (!HasNode("RegionalMutatorRegistry"))
        {
            AddChild(RegionalMutatorRegistry);
            RegionalMutatorRegistry.Name = "RegionalMutatorRegistry";
        }

        if (!HasNode("FactionConsequencesResolver"))
        {
            AddChild(FactionConsequences);
            FactionConsequences.Name = "FactionConsequencesResolver";
        }

        Orchestrator.Instance?.BindCampaignSystems(this);
        _saveManager = GetNodeOrNull<SaveManager>("/root/SaveManager")
            ?? throw new InvalidOperationException("CampaignDirector requires the active SaveManager.");
        _saveManager.GameLoaded += OnWorldEventSaveLoaded;
        _worldBossScheduleTimer = new Timer
        {
            Name = "WorldBossScheduleTimer",
            OneShot = true
        };
        _worldBossScheduleTimer.Timeout += OnWorldBossScheduleTimerTimeout;
        AddChild(_worldBossScheduleTimer);
        EnsureStartingSquad();
        LoadCampaign();
        ScheduleWorldBossTimer();
    }

    public override void _ExitTree()
    {
        if (_saveManager is not null && GodotObject.IsInstanceValid(_saveManager))
            _saveManager.GameLoaded -= OnWorldEventSaveLoaded;
        if (_worldBossScheduleTimer is not null &&
            GodotObject.IsInstanceValid(_worldBossScheduleTimer))
        {
            _worldBossScheduleTimer.Timeout -= OnWorldBossScheduleTimerTimeout;
            _worldBossScheduleTimer.Stop();
        }
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public async Task<bool> CloseActiveWorldBoss()
    {
        SaveManager saveManager = _saveManager
            ?? throw new InvalidOperationException("CampaignDirector has no active SaveManager.");
        WorldEventSaveData state = saveManager.CurrentData.WorldEvent;
        if (!state.WorldBossActive)
            return false;

        _worldEventScheduler.CloseActiveWorldBoss(state);
        if (!await saveManager.SaveGameAsync())
        {
            GD.PushError("[CampaignDirector] Could not persist the closed world boss event.");
            return false;
        }

        _announcedWorldBossTargetUnixSeconds = 0;
        ScheduleWorldBossTimer();
        return true;
    }

    private void OnWorldEventSaveLoaded(int slot)
    {
        if (slot == 1)
            ScheduleWorldBossTimer();
    }

    private void ScheduleWorldBossTimer()
    {
        SaveManager saveManager = _saveManager
            ?? throw new InvalidOperationException("CampaignDirector has no active SaveManager.");
        Timer timer = _worldBossScheduleTimer
            ?? throw new InvalidOperationException("World boss schedule timer is not initialized.");
        timer.Stop();

        long now = checked((long)Time.GetUnixTimeFromSystem());
        WorldEventSaveData state = saveManager.CurrentData.WorldEvent;
        WorldEventSnapshot snapshot = _worldEventScheduler.Evaluate(state, now);
        if (snapshot.IsActive)
        {
            EventBus.Instance.EmitWorldEventChanged(snapshot);
            return;
        }

        if (TryPublishWorldBossCountdown(state, now))
        {
            timer.Start(Math.Max(0.1, state.NextEventUnixSeconds - now));
            return;
        }

        long delay = BossCountdownSchedule.SecondsUntilNextCallback(
            state.NextEventUnixSeconds,
            now);
        if (delay > 0)
            timer.Start(delay);
    }

    private async void OnWorldBossScheduleTimerTimeout()
    {
        SaveManager saveManager = _saveManager
            ?? throw new InvalidOperationException("CampaignDirector has no active SaveManager.");
        WorldEventSaveData state = saveManager.CurrentData.WorldEvent;
        if (state.WorldBossActive)
            return;

        long now = checked((long)Time.GetUnixTimeFromSystem());
        long target = state.NextEventUnixSeconds;
        Timer timer = _worldBossScheduleTimer
            ?? throw new InvalidOperationException("World boss schedule timer is not initialized.");
        if (TryPublishWorldBossCountdown(state, now))
        {
            timer.Start(Math.Max(0.1, target - now));
            return;
        }

        if (now < target)
        {
            timer.Start(target - now);
            return;
        }

        WorldEventSnapshot snapshot = _worldEventScheduler.Evaluate(state, now);
        if (!snapshot.IsActive)
            throw new InvalidOperationException("World boss schedule reached its target without activating.");

        EventBus.Instance.EmitWorldEventChanged(snapshot);
        if (!await saveManager.SaveGameAsync())
            GD.PushError("[CampaignDirector] Could not persist the activated world boss event.");
        _announcedWorldBossTargetUnixSeconds = 0;
    }

    internal bool TryPublishWorldBossCountdown(WorldEventSaveData state, long utcUnixSeconds)
    {
        ArgumentNullException.ThrowIfNull(state);
        long target = state.NextEventUnixSeconds;
        if (!BossCountdownSchedule.IsWarningDue(target, utcUnixSeconds))
            return false;

        if (_announcedWorldBossTargetUnixSeconds != target)
        {
            _announcedWorldBossTargetUnixSeconds = target;
            EventBus.Instance.EmitBossCountdownDue(WorldEventBossId, target);
        }

        return true;
    }

    public Godot.Collections.Array<Godot.Collections.Dictionary> GetSquadSnapshot()
    {
        Godot.Collections.Array<Godot.Collections.Dictionary> members = new();
        foreach (CampaignSquadMember member in _roster)
        {
            members.Add(member.ToJson());
        }

        return members;
    }

    public Godot.Collections.Array<string> GetAvailableRecruitsSnapshot()
    {
        Godot.Collections.Array<string> recruits = new();
        foreach (string recruit in _availableRecruits)
        {
            recruits.Add(recruit);
        }

        return recruits;
    }

    public Error StartNewCampaign(
        string initialRegion = "Mar del Plata",
        string initialCityBlock = "Puerto")
    {
        if (IsNetworkClient())
        {
            return Error.Unauthorized;
        }

        if (string.IsNullOrWhiteSpace(initialRegion) ||
            string.IsNullOrWhiteSpace(initialCityBlock))
        {
            return Error.InvalidParameter;
        }

        _roster.Clear();
        _missionHistory.Clear();
        _availableRecruits.Clear();
        _availableRecruits.AddRange(RecruitmentPool);
        _nextRecruitId = 1;
        _missionNumber = 0;
        CurrentRegion = initialRegion.Trim();
        CurrentCityBlock = initialCityBlock.Trim();
        Morale = 0.75f;
        EnemyAggression = 0.5f;
        ResourceScarcity = 0.35f;
        RegionalResistance = 0.5f;
        EnsureStartingSquad();
        SaveAndPublish();
        return Error.Ok;
    }

    public Error CompleteMission(
        string region,
        string cityBlock,
        Godot.Collections.Dictionary factionMetrics,
        Godot.Collections.Array<string> loot,
        Godot.Collections.Array<string> casualtyIds)
    {
        if (P2PNetworkManager.Instance is { IsNetworkActive: true, IsHost: false })
        {
            return Error.Unauthorized;
        }

        if (string.IsNullOrWhiteSpace(region) ||
            string.IsNullOrWhiteSpace(cityBlock) ||
            !TryReadMetrics(factionMetrics, out Godot.Collections.Dictionary<string, float> metrics))
        {
            return Error.InvalidParameter;
        }

        CurrentRegion = region.Trim();
        CurrentCityBlock = cityBlock.Trim();
        _missionNumber++;

        Godot.Collections.Array<Godot.Collections.Dictionary> casualties = new();
        HashSet<string> recordedIds = new(StringComparer.Ordinal);
        foreach (string memberId in casualtyIds)
        {
            if (!recordedIds.Add(memberId))
            {
                continue;
            }

            CampaignSquadMember? member = _roster.Find(candidate =>
                candidate.Id == memberId && candidate.IsActive);
            if (member is null)
            {
                continue;
            }

            member.IsActive = false;
            member.DiedOnMission = _missionNumber;
            Morale = Mathf.Clamp(Morale - 0.15f, 0.0f, 1.0f);
            casualties.Add(new Godot.Collections.Dictionary
            {
                ["member_id"] = member.Id,
                ["call_sign"] = member.CallSign,
                ["role"] = member.Role,
                ["mission"] = _missionNumber
            });
        }

        float liberation = GetMetric(metrics, "liberation", 0.0f);
        Morale = Mathf.Clamp(Morale + liberation * 0.05f, 0.0f, 1.0f);
        RegionalResistance = GetMetric(metrics, "regional_resistance", RegionalResistance);

        string regionKey = CurrentRegion.Replace(' ', '_').Replace("-", "_").ToLowerInvariant();
        float horizonDistortion = Mathf.Clamp(RegionalResistance * 0.5f + ResourceScarcity * 0.5f, 0.0f, 1.0f);
        Orchestrator.Instance?.NotifyMissionOutcome(
            regionKey,
            horizonDistortion,
            ResourceScarcity,
            Morale);

        Godot.Collections.Array<string> securedLoot = new();
        foreach (string item in loot)
        {
            if (!string.IsNullOrWhiteSpace(item))
            {
                securedLoot.Add(item.Trim());
            }
        }

        Godot.Collections.Dictionary report = new()
        {
            ["version"] = PayloadVersion,
            ["type"] = "mission_completion",
            ["mission_number"] = _missionNumber,
            ["region"] = CurrentRegion,
            ["city_block"] = CurrentCityBlock,
            ["liberation"] = liberation,
            ["faction_metrics"] = metrics,
            ["casualties"] = casualties,
            ["loot"] = securedLoot,
            ["squad_morale"] = Morale
        };

        string reportJson = Json.Stringify(report);
        _missionHistory.Add(reportJson);
        if (_missionHistory.Count > MaximumMissionHistory)
        {
            _missionHistory.RemoveAt(0);
        }

        Error directorResult = TryApplyDirectorResponse(
            BuildLocalDirectorResponseJson(metrics),
            out string directorError);
        if (directorResult != Error.Ok)
        {
            GD.PushError($"Local Syneris director produced an invalid response: {directorError}");
            EmitSignal(SignalName.CampaignError, directorError);
        }

        SaveAndPublish();
        EmitSignal(SignalName.MissionCompleted, reportJson);

        if (Orchestrator.Instance is { } orchestrator)
        {
            orchestrator.SubmitObservation(new SynerisObservation(
                SynerisObservationKind.WorldEvent,
                new StringName("campaign.mission_completed"),
                liberation,
                Vector3.Zero));
        }

        return Error.Ok;
    }

    public Error ApplyDirectorResponse(string responseJson)
    {
        Error validation = TryApplyDirectorResponse(responseJson, out string validationMessage);
        if (validation != Error.Ok)
        {
            EmitSignal(
                SignalName.CampaignError,
                $"Director response JSON was rejected: {validationMessage}");
            return validation;
        }

        SaveAndPublish();
        return Error.Ok;
    }

    public Error Recruit(string callsign)
    {
        if (IsNetworkClient() ||
            string.IsNullOrWhiteSpace(callsign) ||
            ActiveSquadSize >= 4 ||
            !_availableRecruits.Remove(callsign))
        {
            return IsNetworkClient() ? Error.Unauthorized : Error.InvalidParameter;
        }

        _roster.Add(new CampaignSquadMember(
            $"recruit_{_nextRecruitId++}",
            callsign,
            "Volunteer"));
        Morale = Mathf.Clamp(Morale + 0.05f, 0.0f, 1.0f);
        SaveAndPublish();
        return Error.Ok;
    }

    public Error CustomizeLoadout(
        string memberId,
        string weaponPart,
        string gadget)
    {
        if (IsNetworkClient())
        {
            return Error.Unauthorized;
        }

        CampaignSquadMember? member = _roster.Find(candidate =>
            candidate.Id == memberId && candidate.IsActive);
        if (member is null ||
            string.IsNullOrWhiteSpace(weaponPart) ||
            string.IsNullOrWhiteSpace(gadget))
        {
            return Error.InvalidParameter;
        }

        member.WeaponPart = weaponPart.Trim();
        member.Gadget = gadget.Trim();
        SaveAndPublish();
        return Error.Ok;
    }

    public string ExportStateJson()
    {
        return Json.Stringify(ToJson());
    }

    public Error ApplySynchronizedState(string stateJson)
    {
        Error result = LoadFromJson(stateJson);
        if (result != Error.Ok)
        {
            EmitSignal(SignalName.CampaignError, "Synchronized campaign state was invalid.");
            return result;
        }

        SaveCampaign();
        EmitStateChanged();
        return Error.Ok;
    }

    private void EnsureStartingSquad()
    {
        if (_roster.Count > 0)
        {
            return;
        }

        for (int i = 0; i < StartingCallsigns.Length; i++)
        {
            _roster.Add(new CampaignSquadMember(
                $"squad_{i + 1}",
                StartingCallsigns[i],
                i == 0 ? "Leader" : "Rifle"));
        }
    }

    private void LoadCampaign()
    {
        if (string.IsNullOrWhiteSpace(SavePath))
        {
            SavePath = "user://campaign_state.json";
        }

        string absolutePath = ProjectSettings.GlobalizePath(SavePath);
        string? parentDirectory = System.IO.Path.GetDirectoryName(absolutePath);
        if (!string.IsNullOrEmpty(parentDirectory) && !System.IO.Directory.Exists(parentDirectory))
        {
            System.IO.Directory.CreateDirectory(parentDirectory);
        }

        if (!FileAccess.FileExists(SavePath))
        {
            return;
        }

        using FileAccess? file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
        if (file is null)
        {
            GD.PushError($"Campaign save could not be opened: {SavePath} ({FileAccess.GetOpenError()}).");
            return;
        }

        Error result = LoadFromJson(file.GetAsText());
        if (result != Error.Ok)
        {
            GD.PushError($"Campaign save contains invalid data and was not overwritten: {SavePath}.");
        }
    }

    private void SaveCampaign()
    {
        if (string.IsNullOrWhiteSpace(SavePath))
        {
            SavePath = "user://campaign_state.json";
        }

        string absolutePath = ProjectSettings.GlobalizePath(SavePath);
        string? parentDirectory = System.IO.Path.GetDirectoryName(absolutePath);
        if (!string.IsNullOrEmpty(parentDirectory) && !System.IO.Directory.Exists(parentDirectory))
        {
            System.IO.Directory.CreateDirectory(parentDirectory);
        }

        using FileAccess? file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (file is null)
        {
            GD.PushError($"Campaign save could not be written: {SavePath} ({FileAccess.GetOpenError()}).");
            EmitSignal(SignalName.CampaignError, $"Could not save campaign to '{SavePath}'.");
            return;
        }

        file.StoreString(ExportStateJson());
    }

    private Godot.Collections.Dictionary ToJson()
    {
        Godot.Collections.Array<Godot.Collections.Dictionary> members = GetSquadSnapshot();
        Godot.Collections.Array<string> recruits = GetAvailableRecruitsSnapshot();
        Godot.Collections.Array<string> missionHistory = new();
        foreach (string report in _missionHistory)
        {
            missionHistory.Add(report);
        }

        return new Godot.Collections.Dictionary
        {
            ["version"] = PayloadVersion,
            ["mission_number"] = _missionNumber,
            ["region"] = CurrentRegion,
            ["city_block"] = CurrentCityBlock,
            ["morale"] = Morale,
            ["enemy_aggression"] = EnemyAggression,
            ["resource_scarcity"] = ResourceScarcity,
            ["regional_resistance"] = RegionalResistance,
            ["next_recruit_id"] = _nextRecruitId,
            ["roster"] = members,
            ["available_recruits"] = recruits,
            ["mission_history"] = missionHistory
        };
    }

    private Error LoadFromJson(string json)
    {
        if (!TryParseJson(json, out Variant parsed, out _))
        {
            return Error.ParseError;
        }

        if (parsed.VariantType != Variant.Type.Dictionary)
        {
            GD.PushWarning("Campaign state root is not a JSON object.");
            return Error.ParseError;
        }

        Godot.Collections.Dictionary state = parsed.AsGodotDictionary();
        if (ReadInt(state, "version", -1) != PayloadVersion)
        {
            GD.PushWarning("Campaign state schema version is unsupported.");
            return Error.InvalidData;
        }

        if (!state.TryGetValue("roster", out Variant rosterVariant) ||
            rosterVariant.VariantType != Variant.Type.Array)
        {
            GD.PushWarning("Campaign state roster is missing or is not an array.");
            return Error.InvalidData;
        }

        if (!state.TryGetValue("available_recruits", out Variant recruitsVariant) ||
            recruitsVariant.VariantType != Variant.Type.Array)
        {
            GD.PushWarning("Campaign state recruit pool is missing or is not an array.");
            return Error.InvalidData;
        }

        List<CampaignSquadMember> roster = new();
        foreach (Variant memberVariant in rosterVariant.AsGodotArray())
        {
            if (memberVariant.VariantType != Variant.Type.Dictionary)
            {
                GD.PushWarning("Campaign state contains a non-object squad member.");
                return Error.InvalidData;
            }

            if (!CampaignSquadMember.TryFromJson(
                    memberVariant.AsGodotDictionary(), out CampaignSquadMember? member))
            {
                GD.PushWarning("Campaign state contains a malformed squad member.");
                return Error.InvalidData;
            }

            roster.Add(member!);
        }

        List<string> recruits = new();
        foreach (Variant recruitVariant in recruitsVariant.AsGodotArray())
        {
            if (recruitVariant.VariantType != Variant.Type.String)
            {
                GD.PushWarning("Campaign state recruit pool contains a non-string entry.");
                return Error.InvalidData;
            }

            recruits.Add(recruitVariant.AsString());
        }

        if (roster.FindAll(member => member.IsActive).Count > 4)
        {
            GD.PushWarning("Campaign state exceeds the four-member active squad limit.");
            return Error.InvalidData;
        }

        _roster.Clear();
        _roster.AddRange(roster);
        _availableRecruits.Clear();
        _availableRecruits.AddRange(recruits);
        _missionHistory.Clear();
        if (state.TryGetValue("mission_history", out Variant historyVariant) &&
            historyVariant.VariantType == Variant.Type.Array)
        {
            foreach (Variant report in historyVariant.AsGodotArray())
            {
                if (report.VariantType == Variant.Type.String)
                {
                    _missionHistory.Add(report.AsString());
                }
            }
        }

        _missionNumber = Mathf.Max(0, ReadInt(state, "mission_number", 0));
        CurrentRegion = ReadString(state, "region", "Mar del Plata");
        CurrentCityBlock = ReadString(state, "city_block", "Puerto");
        Morale = ReadClampedFloat(state, "morale", 0.75f);
        EnemyAggression = ReadClampedFloat(state, "enemy_aggression", 0.5f);
        ResourceScarcity = ReadClampedFloat(state, "resource_scarcity", 0.35f);
        RegionalResistance = ReadClampedFloat(state, "regional_resistance", 0.5f);
        _nextRecruitId = Mathf.Max(1, ReadInt(state, "next_recruit_id", 1));
        return Error.Ok;
    }

    private static Error TryParseDirectorResponse(
        string json,
        out float enemyAggression,
        out float resourceScarcity,
        out float regionalResistance,
        out string validationMessage)
    {
        enemyAggression = 0.0f;
        resourceScarcity = 0.0f;
        regionalResistance = 0.0f;
        if (!TryParseJson(json, out Variant parsed, out validationMessage))
        {
            return Error.ParseError;
        }

        if (parsed.VariantType != Variant.Type.Dictionary)
        {
            validationMessage = "The response root must be a JSON object.";
            return Error.ParseError;
        }

        Godot.Collections.Dictionary response = parsed.AsGodotDictionary();
        if (!TryReadClampedFloat(response, "enemy_aggression", out enemyAggression) ||
            !TryReadClampedFloat(response, "resource_scarcity", out resourceScarcity) ||
            !TryReadClampedFloat(response, "regional_resistance", out regionalResistance))
        {
            validationMessage = "All three finite numeric campaign modifiers are required.";
            return Error.InvalidData;
        }

        validationMessage = string.Empty;
        return Error.Ok;
    }

    private Error TryApplyDirectorResponse(string json, out string validationMessage)
    {
        if (IsNetworkClient())
        {
            validationMessage = "Only the host may apply campaign director feedback.";
            return Error.Unauthorized;
        }

        Error validation = TryParseDirectorResponse(
            json,
            out float enemyAggression,
            out float resourceScarcity,
            out float regionalResistance,
            out validationMessage);
        if (validation == Error.Ok)
        {
            EnemyAggression = enemyAggression;
            ResourceScarcity = resourceScarcity;
            RegionalResistance = regionalResistance;
        }

        return validation;
    }

    private static bool TryParseJson(
        string json,
        out Variant parsed,
        out string errorMessage)
    {
        Json parser = new();
        Error result = parser.Parse(json);
        if (result != Error.Ok)
        {
            parsed = default;
            errorMessage = $"{parser.GetErrorMessage()} (line {parser.GetErrorLine()}).";
            return false;
        }

        parsed = parser.Data;
        errorMessage = string.Empty;
        return true;
    }

    private static bool TryReadMetrics(
        Godot.Collections.Dictionary source,
        out Godot.Collections.Dictionary<string, float> metrics)
    {
        metrics = new Godot.Collections.Dictionary<string, float>();
        foreach (Variant key in source.Keys)
        {
            if (key.VariantType != Variant.Type.String &&
                key.VariantType != Variant.Type.StringName)
            {
                return false;
            }

            Variant value = source[key];
            if (value.VariantType != Variant.Type.Float &&
                value.VariantType != Variant.Type.Int)
            {
                return false;
            }

            float metric = (float)value.AsDouble();
            if (!float.IsFinite(metric))
            {
                return false;
            }

            metrics[key.AsString()] = metric;
        }

        return true;
    }

    private string BuildLocalDirectorResponseJson(
        Godot.Collections.Dictionary<string, float> metrics)
    {
        float tension = Orchestrator.Instance?.CrisisTension ?? 0.0f;
        float aggression = Mathf.Clamp(
            0.25f + tension * 0.4f + (1.0f - Morale) * 0.2f,
            0.0f,
            1.0f);
        float scarcity = Mathf.Clamp(
            0.75f - GetMetric(metrics, "resources_secured", 0.5f) * 0.6f,
            0.0f,
            1.0f);
        float resistance = Mathf.Clamp(
            GetMetric(metrics, "regional_resistance", 0.5f),
            0.0f,
            1.0f);
        return Json.Stringify(new Godot.Collections.Dictionary
        {
            ["version"] = PayloadVersion,
            ["enemy_aggression"] = aggression,
            ["resource_scarcity"] = scarcity,
            ["regional_resistance"] = resistance
        });
    }

    private void EmitStateChanged()
    {
        EmitSignal(SignalName.CampaignStateChanged, ExportStateJson());
    }

    private static bool IsNetworkClient()
    {
        return P2PNetworkManager.Instance is { IsNetworkActive: true, IsHost: false };
    }

    private void SaveAndPublish()
    {
        SaveCampaign();
        EmitStateChanged();

        if (P2PNetworkManager.Instance is not { IsNetworkActive: true } network)
        {
            return;
        }

        Error syncResult = network.BroadcastCampaignState(ExportStateJson());
        if (syncResult != Error.Ok)
        {
            string message = $"Campaign state was saved locally but multiplayer sync failed: {syncResult}.";
            GD.PushError(message);
            EmitSignal(SignalName.CampaignError, message);
        }
    }

    private static float GetMetric(
        Godot.Collections.Dictionary<string, float> metrics,
        string key,
        float fallback)
    {
        return metrics.TryGetValue(key, out float value)
            ? Mathf.Clamp(value, 0.0f, 1.0f)
            : fallback;
    }

    private static int ReadInt(Godot.Collections.Dictionary source, string key, int fallback)
    {
        if (!source.TryGetValue(key, out Variant value) ||
            (value.VariantType != Variant.Type.Int && value.VariantType != Variant.Type.Float))
        {
            return fallback;
        }

        double number = value.AsDouble();
        return double.IsFinite(number) &&
            number >= int.MinValue &&
            number <= int.MaxValue &&
            Math.Truncate(number) == number
                ? (int)number
                : fallback;
    }

    private static string ReadString(Godot.Collections.Dictionary source, string key, string fallback)
    {
        return source.TryGetValue(key, out Variant value) &&
            value.VariantType == Variant.Type.String
                ? value.AsString()
                : fallback;
    }

    private static float ReadClampedFloat(
        Godot.Collections.Dictionary source,
        string key,
        float fallback)
    {
        return source.TryGetValue(key, out Variant value) &&
            (value.VariantType == Variant.Type.Float || value.VariantType == Variant.Type.Int) &&
            float.IsFinite((float)value.AsDouble())
                ? Mathf.Clamp((float)value.AsDouble(), 0.0f, 1.0f)
                : fallback;
    }

    private static bool TryReadClampedFloat(
        Godot.Collections.Dictionary source,
        string key,
        out float result)
    {
        result = 0.0f;
        if (!source.TryGetValue(key, out Variant value) ||
            (value.VariantType != Variant.Type.Float && value.VariantType != Variant.Type.Int))
        {
            return false;
        }

        float parsed = (float)value.AsDouble();
        if (!float.IsFinite(parsed))
        {
            return false;
        }

        result = Mathf.Clamp(parsed, 0.0f, 1.0f);
        return true;
    }
}

public sealed class CampaignSquadMember
{
    public string Id { get; }
    public string CallSign { get; }
    public string Role { get; }
    public bool IsActive { get; set; } = true;
    public int DiedOnMission { get; set; }
    public string WeaponPart { get; set; } = "Standard";
    public string Gadget { get; set; } = "Medkit";

    public CampaignSquadMember(string id, string callSign, string role)
    {
        Id = id;
        CallSign = callSign;
        Role = role;
    }

    public Godot.Collections.Dictionary ToJson()
    {
        return new Godot.Collections.Dictionary
        {
            ["id"] = Id,
            ["call_sign"] = CallSign,
            ["role"] = Role,
            ["active"] = IsActive,
            ["died_on_mission"] = DiedOnMission,
            ["weapon_part"] = WeaponPart,
            ["gadget"] = Gadget
        };
    }

    public static bool TryFromJson(
        Godot.Collections.Dictionary value,
        out CampaignSquadMember? member)
    {
        member = null;
        if (!TryString(value, "id", out string id) ||
            !TryString(value, "call_sign", out string callSign) ||
            !TryString(value, "role", out string role) ||
            !TryString(value, "weapon_part", out string weaponPart) ||
            !TryString(value, "gadget", out string gadget) ||
            !value.TryGetValue("active", out Variant activeVariant) ||
            activeVariant.VariantType != Variant.Type.Bool)
        {
            return false;
        }

        CampaignSquadMember parsed = new(id, callSign, role)
        {
            IsActive = activeVariant.AsBool(),
            DiedOnMission = ReadInt(value, "died_on_mission", 0),
            WeaponPart = weaponPart,
            Gadget = gadget
        };
        member = parsed;
        return true;
    }

    private static bool TryString(
        Godot.Collections.Dictionary source,
        string key,
        out string result)
    {
        result = string.Empty;
        if (!source.TryGetValue(key, out Variant value) ||
            value.VariantType != Variant.Type.String)
        {
            return false;
        }

        result = value.AsString();
        return !string.IsNullOrWhiteSpace(result);
    }

    private static int ReadInt(Godot.Collections.Dictionary source, string key, int fallback)
    {
        if (!source.TryGetValue(key, out Variant value) ||
            (value.VariantType != Variant.Type.Int && value.VariantType != Variant.Type.Float))
        {
            return fallback;
        }

        double number = value.AsDouble();
        return double.IsFinite(number) &&
            number >= int.MinValue &&
            number <= int.MaxValue &&
            Math.Truncate(number) == number
                ? (int)number
                : fallback;
    }
}
