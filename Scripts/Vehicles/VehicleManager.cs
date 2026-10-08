using System;
using System.Collections.Generic;
using Godot;
using Sinerys.Vision.Campaign;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;

namespace Sinerys.Vision.Vehicles;

[GlobalClass]
public partial class VehicleManager : Node
{
    public enum VehicleType
    {
        LandRunner,
        AmphibiousHeavy,
        Hovercraft,
        Interdimensional
    }

    private static readonly string[] VehicleDataPaths =
    {
        "res://Data/Vehicles/vehicle_agile.json",
        "res://Data/Vehicles/vehicle_amphibious.json",
        "res://Data/Vehicles/vehicle_hover.json",
        "res://Data/Vehicles/vehicle_interdimensional.json"
    };

    private static readonly string[] VehicleIds =
    {
        "vehicle_agile",
        "vehicle_amphibious",
        "vehicle_hover",
        "vehicle_interdimensional"
    };

    private static readonly Color[] PaintPresets =
    {
        new(0.84f, 0.55f, 0.2f),
        new(0.2f, 0.64f, 0.53f),
        new(0.32f, 0.53f, 0.88f),
        new(0.78f, 0.31f, 0.25f),
        new(0.82f, 0.82f, 0.71f)
    };

    private readonly VehicleChassisData[] _fleet = new VehicleChassisData[4];
    private string _selectedVehicleId = "vehicle_agile";
    private int _scoreStreak;
    private bool _returnToShelterAfterStage;
    private float? _nextStageDuration;

    [Signal]
    public delegate void VehicleStageStartedEventHandler(int vehicleType);

    [Signal]
    public delegate void VehicleStageCompletedEventHandler(bool success, int score);

    [Signal]
    public delegate void VehicleScoreChangedEventHandler(int score);

    public static VehicleManager? Instance { get; private set; }

    public VehicleType CurrentVehicle { get; private set; } = VehicleType.LandRunner;
    public int VehicleScore { get; private set; }
    public int ScrapCollected { get; private set; }
    public int ScoreMultiplier { get; private set; } = 1;
    public float StageTimer { get; private set; }
    public float StageTimeLimit { get; private set; } = 60.0f;
    public bool IsStageActive { get; private set; }
    public bool ShouldReturnToShelterAfterStage => _returnToShelterAfterStage;
    public IReadOnlyList<VehicleChassisData> Fleet => _fleet;
    public VehicleChassisData SelectedVehicle => GetVehicle(_selectedVehicleId);
    public IReadOnlyDictionary<string, string> InstalledModules => SelectedVehicle.InstalledModules;

    public override void _Ready()
    {
        if (Instance is not null && Instance != this)
            throw new InvalidOperationException("Only one VehicleManager may be active.");

        Instance = this;
        LoadFleet();
        if (GlobalManager.Instance is not null)
            GlobalManager.Instance.StateChanged += OnStateChanged;
        GD.Print("[VehicleManager] Ready — four validated vehicle chassis loaded.");
    }

    public override void _ExitTree()
    {
        if (GlobalManager.Instance is not null)
            GlobalManager.Instance.StateChanged -= OnStateChanged;
        if (Instance == this)
            Instance = null;
    }

    public VehicleChassisData GetVehicle(string vehicleId)
    {
        for (int index = 0; index < _fleet.Length; index++)
        {
            VehicleChassisData? vehicle = _fleet[index];
            if (vehicle is not null && vehicle.Id == vehicleId)
                return vehicle;
        }

        throw new ArgumentException($"Unknown vehicle chassis '{vehicleId}'.", nameof(vehicleId));
    }

    public bool TrySelectVehicle(string vehicleId)
    {
        try
        {
            VehicleChassisData vehicle = GetVehicle(vehicleId);
            _selectedVehicleId = vehicle.Id;
            CurrentVehicle = GetVehicleType(vehicle.Category);
            return true;
        }
        catch (ArgumentException)
        {
            GD.PushError($"Vehicle selection rejected: unknown chassis '{vehicleId}'.");
            return false;
        }
    }

    public bool TryApplyModule(string slot, string module)
    {
        if (string.IsNullOrWhiteSpace(slot) ||
            string.IsNullOrWhiteSpace(module) ||
            !SelectedVehicle.Slots.TryGetValue(slot, out int capacity) ||
            capacity <= 0 ||
            !IsCompatibleModule(slot, module))
        {
            GD.PushError($"Vehicle module rejected: slot '{slot}' is unavailable.");
            return false;
        }

        SelectedVehicle.InstalledModules[slot] = module;
        return true;
    }

    public float GetEffectiveStat(string statName)
    {
        VehicleChassisData vehicle = SelectedVehicle;
        float value = vehicle.GetStat(statName);
        float multiplier = 1.0f;

        if ((statName == "armor" || statName == "shield") &&
            vehicle.InstalledModules.TryGetValue("armor", out string? armorModule) &&
            armorModule == "Reinforced plating")
        {
            multiplier += 0.2f;
        }

        if (statName == "firepower" &&
            vehicle.InstalledModules.TryGetValue("weapons", out string? weaponModule) &&
            weaponModule == "Pulse array")
        {
            multiplier += 0.18f;
        }

        if (statName == "speed" &&
            vehicle.InstalledModules.TryGetValue("engine", out string? engineModule) &&
            engineModule == "Vector drive")
        {
            multiplier += 0.15f;
        }

        if (vehicle.InstalledModules.TryGetValue("gadgets", out string? gadgetModule) &&
            gadgetModule == "Field kit")
        {
            multiplier += 0.08f;
        }

        if (statName == "shield" &&
            vehicle.InstalledModules.TryGetValue("shield", out string? shieldModule) &&
            shieldModule == "Shield matrix")
        {
            multiplier += 0.2f;
        }

        return value * multiplier;
    }

    public void ApplyPaintPreset(int presetIndex)
    {
        if (presetIndex < 0 || presetIndex >= PaintPresets.Length)
            throw new ArgumentOutOfRangeException(nameof(presetIndex));
        SelectedVehicle.Customization.PrimaryColor = PaintPresets[presetIndex].ToHtml();
    }

    public void ApplyDecal(int decalIndex)
    {
        if (decalIndex is < 0 or > 4)
            throw new ArgumentOutOfRangeException(nameof(decalIndex));
        SelectedVehicle.Customization.Decal = decalIndex == 0 ? null : $"decal_{decalIndex}";
    }

    public void SetReturnToShelterAfterStage(bool returnToShelter) =>
        _returnToShelterAfterStage = returnToShelter;

    public void ConfigureNextStageDuration(float seconds)
    {
        if (!float.IsFinite(seconds) || seconds <= 0.0f || seconds > 300.0f)
            throw new ArgumentOutOfRangeException(nameof(seconds));
        _nextStageDuration = seconds;
    }

    public void StartVehicleStage(VehicleType type)
    {
        CurrentVehicle = type;
        VehicleScore = 0;
        ScrapCollected = 0;
        ScoreMultiplier = 1;
        _scoreStreak = 0;
        StageTimer = 0.0f;
        StageTimeLimit = _nextStageDuration ?? 60.0f;
        _nextStageDuration = null;
        IsStageActive = true;
        EmitSignal(SignalName.VehicleStageStarted, (int)type);
        GD.Print($"[VehicleManager] Arcade stage started: {type} — {StageTimeLimit:F0}s.");
    }

    public override void _Process(double delta)
    {
        if (!IsStageActive)
            return;

        StageTimer += (float)delta;
        if (StageTimer >= StageTimeLimit)
            CompleteStage(true);
    }

    public int AwardArcadeAction(int baseScore, int scrap)
    {
        if (!IsStageActive || baseScore < 0 || scrap < 0)
            return 0;

        _scoreStreak++;
        ScoreMultiplier = Mathf.Min(1 + _scoreStreak / 3, 5);
        int awarded = checked(baseScore * ScoreMultiplier);
        VehicleScore = checked(VehicleScore + awarded);
        ScrapCollected = checked(ScrapCollected + scrap);
        ConquerOfDarkness.Orchestrator.Instance?.AddPoints(awarded, scrap);
        EmitSignal(SignalName.VehicleScoreChanged, VehicleScore);
        return awarded;
    }

    public void RegisterVehicleHit()
    {
        _scoreStreak = 0;
        ScoreMultiplier = 1;
    }

    public void CompleteStage(bool success)
    {
        if (!IsStageActive)
            return;

        IsStageActive = false;
        EmitSignal(SignalName.VehicleStageCompleted, success, VehicleScore);
        GD.Print($"[VehicleManager] Arcade stage complete — score={VehicleScore}, scrap={ScrapCollected}, success={success}.");

        GlobalManager? global = GlobalManager.Instance;
        if (global is null)
            throw new InvalidOperationException("GlobalManager is required to finish a vehicle stage.");

        global.PlayerScore = checked(global.PlayerScore + VehicleScore);
        if (_returnToShelterAfterStage)
        {
            _returnToShelterAfterStage = false;
            CampaignManager.Instance.CancelActiveNodeFlow();
            global.OpenShelterCamp();
            SceneTransitionManager.Instance?.TransitionToShelterCamp();
            return;
        }

        CampaignManager campaignManager = CampaignManager.Instance;
        if (!string.IsNullOrEmpty(campaignManager.ActiveNodeFlowJson))
        {
            campaignManager.CompleteCampaignBonusStage(success, VehicleScore, ScrapCollected);
            global.SetMode(GameMode.FFTCampaign);
            global.SetState(GameState.CampaignMap);
            SceneTransitionManager.Instance.TransitionToNpcDialogue();
            return;
        }

        bool campaignNodeHandled = campaignManager.CompleteSelectedVehicleBonusNode(success);
        var result = new MissionResultPayload
        {
            Mode = "vehicle_bonus",
            MissionId = global.CurrentMissionIndex,
            CampaignNodeId = campaignManager.CurrentNodeId,
            Success = success,
            Score = VehicleScore,
            Scrap = ScrapCollected
        };
        result.Validate();
        global.RecordMissionResultJson(GamePayloadJson.Serialize(result));

        if (success && !campaignNodeHandled)
        {
            global.MissionCompleted(global.CurrentMissionIndex);
        }
        else
        {
            global.SetMode(GameMode.FFTCampaign);
            global.SetState(GameState.CampaignMap);
        }

        SceneTransitionManager.Instance?.TransitionToNpcDialogue();
    }

    public void EndVehicleStage()
    {
        IsStageActive = false;
        VehicleScore = 0;
        ScrapCollected = 0;
        StageTimer = 0.0f;
    }

    public float GetTimeRemaining() => Mathf.Max(0.0f, StageTimeLimit - StageTimer);

    private void LoadFleet()
    {
        var options = new System.Text.Json.JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        for (int index = 0; index < VehicleDataPaths.Length; index++)
        {
            string json = FileAccess.GetFileAsString(VehicleDataPaths[index]);
            VehicleChassisData vehicle =
                System.Text.Json.JsonSerializer.Deserialize<VehicleChassisData>(json, options)
                ?? throw new InvalidOperationException($"Vehicle data could not be parsed: '{VehicleDataPaths[index]}'.");
            vehicle.Validate(VehicleIds[index]);
            _fleet[index] = vehicle;
        }
    }

    private void OnStateChanged(GameState newState, GameState oldState)
    {
        if (newState == GameState.VehicleBonus)
        {
            GameMode mode = GlobalManager.Instance?.CurrentMode ?? GameMode.VehicleBonusStage;
            VehicleType type = mode == GameMode.InterdimensionalRun
                ? VehicleType.Interdimensional
                : GetVehicleType(SelectedVehicle.Category);
            StartVehicleStage(type);
        }
        else if (oldState == GameState.VehicleBonus)
        {
            EndVehicleStage();
        }
    }

    private static VehicleType GetVehicleType(string category) => category switch
    {
        "land" => VehicleType.LandRunner,
        "amphibious" => VehicleType.AmphibiousHeavy,
        "hover" => VehicleType.Hovercraft,
        "interdimensional" => VehicleType.Interdimensional,
        _ => throw new InvalidOperationException($"Unsupported vehicle category '{category}'.")
    };

    private static bool IsCompatibleModule(string slot, string module) => (slot, module) switch
    {
        ("armor", "Reinforced plating") => true,
        ("weapons", "Pulse array") => true,
        ("engine", "Vector drive") => true,
        ("gadgets", "Field kit") => true,
        ("shield", "Shield matrix") => true,
        _ => false
    };
}
