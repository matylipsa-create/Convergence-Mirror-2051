using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ConquerOfDarkness;
using Convergence.Combat;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Vehicles;
using FileAccess = Godot.FileAccess;

namespace Sinerys.Vision.Campaign
{
    public enum CampaignNodeType
    {
        Start,
        Story,
        Combat,
        Boss,
        Event,
        Shop,
        Camp,
        Breach,
        Bonus,
        VehicleBonus,
        InterdimensionalRun,
        Hub
    }

    public partial class CampaignManager : Node
    {
        private static CampaignManager? _instance;
        public static CampaignManager Instance =>
            _instance ?? throw new System.InvalidOperationException("CampaignManager is not initialized.");

        [Signal] public delegate void NodeSelectedEventHandler(int nodeId);
        [Signal] public delegate void CampaignProgressEventHandler(int completed, int total);
        [Signal] public delegate void MapReadyEventHandler();
        [Signal] public delegate void CampaignMapUpdatedEventHandler();

        public Godot.Collections.Dictionary<int, CampaignNode> Nodes { get; private set; } = new();
        public int CurrentNodeId { get; private set; } = 0;
        private bool _vehicleBonusNodeActive;
        public string ActiveNodeFlowJson { get; private set; } = string.Empty;
        public bool HasActiveNodeFlow => !string.IsNullOrEmpty(ActiveNodeFlowJson);

        public override void _Ready()
        {
            _instance = this;
            BuildCampaignMap();
            GD.Print($"[CampaignManager] FFT-style map built — {Nodes.Count} nodes.");
            EmitSignal(SignalName.MapReady);
        }

        private void BuildCampaignMap()
        {
            var syncManager = JSONSyncManager.Instance;
            if (syncManager == null)
            {
                throw new InvalidOperationException("[CampaignManager] JSONSyncManager is not available.");
            }

            const string bossRosterPath = "res://Data/Bosses/boss_roster.json";
            if (!FileAccess.FileExists(bossRosterPath))
                throw new FileNotFoundException($"Boss roster was not found: '{bossRosterPath}'.");

            BossCatalogDocument roster;
            try
            {
                roster = JsonSerializer.Deserialize<BossCatalogDocument>(
                    FileAccess.GetFileAsString(bossRosterPath),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                    ?? throw new InvalidDataException("Boss roster is empty.");
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Boss roster '{bossRosterPath}' contains invalid JSON.", exception);
            }

            if (roster.SchemaVersion != 1 ||
                roster.BossTypes is null ||
                roster.BossTypes.Count != EncounterProfiles.CampaignBossCount)
                throw new InvalidDataException("Boss roster must use schema version 1 and contain seven bosses.");

            var campaign = new CampaignJSON
            {
                CampaignId = "seven_boss_campaign",
                CampaignName = "The Seven Bosses",
                TotalNodes = roster.BossTypes.Count,
                TotalMissions = roster.BossTypes.Count,
                StartNodeId = 1,
                FinalNodeId = roster.BossTypes.Count,
                Version = "1.0.0"
            };
            var bossIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int index = 0; index < roster.BossTypes.Count; index++)
            {
                BossDefinition boss = roster.BossTypes[index];
                if (string.IsNullOrWhiteSpace(boss.Id) ||
                    !bossIds.Add(boss.Id) ||
                    string.IsNullOrWhiteSpace(boss.Name) ||
                    string.IsNullOrWhiteSpace(boss.Arena) ||
                    string.IsNullOrWhiteSpace(boss.Mechanic) ||
                    boss.MinionTypes is null || boss.MinionTypes.Length == 0 ||
                    !IsValidHexColor(boss.ColorHex))
                {
                    throw new InvalidDataException($"Boss roster entry at index {index} is incomplete or invalid.");
                }

                int nodeId = index + 1;
                var mission = new MissionData
                {
                    Id = index,
                    MissionId = boss.Id,
                    Name = boss.Name,
                    Description = boss.MechanicDescription,
                    Type = "Boss",
                    Difficulty = index + 1,
                    WaveCount = EncounterProfiles.CampaignWavesPerBoss,
                    EnemyTypes = boss.MinionTypes.ToList(),
                    BossId = boss.Id,
                    CampaignNode = nodeId.ToString(),
                    MapX = index * 120,
                    MapY = index % 2 == 0 ? 0 : 80,
                    IsUnlocked = index == 0,
                    BossBiomeId = boss.Arena,
                    BossMechanic = boss.Mechanic,
                    BossColor = boss.ColorHex,
                    BossReferenceImage = boss.ReferenceImage
                };
                campaign.Missions.Add(mission);

                var nodeData = new CampaignNodeData
                {
                    Id = nodeId,
                    Name = boss.Name,
                    Type = "Boss",
                    MapPosition = new CampaignMapPositionData { X = mission.MapX, Y = mission.MapY },
                    MissionId = boss.Id,
                    IsUnlocked = index == 0,
                    BossId = boss.Id,
                    BiomeId = boss.Arena,
                    BossMechanic = boss.Mechanic,
                    BossColor = boss.ColorHex,
                    ReferenceImage = boss.ReferenceImage
                };
                if (index + 1 < roster.BossTypes.Count)
                    nodeData.Connections.Add(nodeId + 1);
                campaign.Nodes.Add(nodeData);

                string referencePath = $"res://Assets/References/Bosses/{boss.ReferenceImage}";
                string referenceStatus = FileAccess.FileExists(referencePath) ? "available" : "not present";
                GD.Print(
                    $"[CampaignManager] Boss profile: {boss.Name} / {boss.Arena} / " +
                    $"reference {referenceStatus}: {boss.ReferenceImage}");
            }

            syncManager.ReplaceWithGeneratedCampaign(campaign);
            foreach (CampaignNodeData nodeData in campaign.Nodes)
            {
                MissionData? mission = syncManager.GetMissionByCampaignId(nodeData.MissionId!);
                if (mission is null)
                    throw new InvalidDataException($"Generated node {nodeData.Id} has no matching boss mission.");

                var node = new CampaignNode
                {
                    Id = nodeData.Id,
                    Name = nodeData.Name,
                    Type = CampaignNodeType.Boss,
                    MapPosition = new Vector2I(nodeData.MapPosition.X, nodeData.MapPosition.Y),
                    IsUnlocked = nodeData.IsUnlocked,
                    IsCompleted = nodeData.IsCompleted,
                    MissionId = nodeData.MissionId!,
                    BossId = nodeData.BossId,
                    BiomeId = nodeData.BiomeId,
                    BossMechanic = nodeData.BossMechanic,
                    BossColor = ParseHexColor(nodeData.BossColor)
                };

                foreach (int connectionId in nodeData.Connections)
                    node.Connections.Add(connectionId);
                Nodes[node.Id] = node;
            }

            foreach (CampaignNode node in Nodes.Values)
            {
                foreach (int connectionId in node.Connections)
                {
                    if (!Nodes.ContainsKey(connectionId))
                        throw new InvalidDataException(
                            $"Generated boss node {node.Id} references missing node {connectionId}.");
                }
            }
        }

        private static bool IsValidHexColor(string value) =>
            value.Length == 7 &&
            value[0] == '#' &&
            byte.TryParse(value.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber, null, out _) &&
            byte.TryParse(value.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber, null, out _) &&
            byte.TryParse(value.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber, null, out _);

        private static Color ParseHexColor(string value)
        {
            if (!IsValidHexColor(value))
                throw new InvalidDataException($"Invalid boss color '{value}'.");

            byte red = byte.Parse(value.AsSpan(1, 2), System.Globalization.NumberStyles.HexNumber);
            byte green = byte.Parse(value.AsSpan(3, 2), System.Globalization.NumberStyles.HexNumber);
            byte blue = byte.Parse(value.AsSpan(5, 2), System.Globalization.NumberStyles.HexNumber);
            return new Color(red / 255.0f, green / 255.0f, blue / 255.0f);
        }

        public CampaignNode? GetNode(int id)
        {
            return Nodes.GetValueOrDefault(id);
        }

        public List<CampaignNode> GetUnlockedNodes()
        {
            return Nodes.Values.Where(n => n.IsUnlocked && !n.IsCompleted).ToList();
        }

        public void SelectNode(int nodeId)
        {
            var node = GetNode(nodeId);
            if (node == null || !node.IsUnlocked || node.IsCompleted) return;

            CurrentNodeId = nodeId;
            EmitSignal(SignalName.NodeSelected, nodeId);
            GD.Print($"[CampaignManager] Node selected: {node.Name} (type={node.Type})");

            if (node.Type == CampaignNodeType.Start)
            {
                CompleteMapNode(node);
                JSONSyncManager.Instance?.CompleteCampaignNode(nodeId);
                return;
            }

            switch (node.Type)
            {
                case CampaignNodeType.Combat:
                case CampaignNodeType.Boss:
                case CampaignNodeType.Breach:
                    BeginCampaignNodeSequence(node);
                    break;
                case CampaignNodeType.VehicleBonus:
                    _vehicleBonusNodeActive = true;
                    VehicleManager.Instance?.SetReturnToShelterAfterStage(false);
                    GlobalManager.Instance.StartVehicleBonus();
                    SceneTransitionManager.Instance.TransitionToVehicleBonus();
                    break;
                case CampaignNodeType.InterdimensionalRun:
                    _vehicleBonusNodeActive = true;
                    VehicleManager.Instance?.TrySelectVehicle("vehicle_interdimensional");
                    VehicleManager.Instance?.SetReturnToShelterAfterStage(false);
                    GlobalManager.Instance.StartInterdimensionalRun();
                    SceneTransitionManager.Instance.TransitionToInterdimensionalRun();
                    break;
                case CampaignNodeType.Story:
                case CampaignNodeType.Event:
                case CampaignNodeType.Shop:
                    var eventMission = GetMissionForNode(node);
                    if (eventMission != null && eventMission.EnemyTypes.Count > 0)
                    {
                        StartCampaignMission(node);
                    }
                    else
                    {
                        CompleteOptionalNode(node);
                    }
                    break;
                case CampaignNodeType.Camp:
                    CompleteOptionalNode(node);
                    GlobalManager.Instance.OpenSSAlluvion();
                    SceneTransitionManager.Instance.TransitionToSSAlluvion();
                    break;
                case CampaignNodeType.Hub:
                    var mission = GetMissionForNode(node);
                    if (mission != null && mission.EnemyTypes.Count > 0)
                    {
                        StartCampaignMission(node);
                    }
                    else
                    {
                        CompleteOptionalNode(node);
                    }
                    break;
            }
        }

        private void CompleteOptionalNode(CampaignNode node)
        {
            var mission = GetMissionForNode(node);
            if (mission != null)
                JSONSyncManager.Instance?.SetMissionCompleted(mission.Id, true);
            else
                JSONSyncManager.Instance?.CompleteCampaignNode(node.Id);

            CompleteMapNode(node);
            GD.Print($"[CampaignManager] Node {node.Id} completed — {node.Name}.");
        }

        private void BeginCampaignNodeSequence(CampaignNode node)
        {
            MissionData? mission = GetMissionForNode(node);
            if (mission is null)
            {
                GD.PushError($"[CampaignManager] Node {node.Id} has no valid mission '{node.MissionId}'.");
                return;
            }

            int difficulty = GlobalManager.Instance.CampaignDifficulty;
            var flow = new CampaignNodeFlowPayload
            {
                NodeId = node.Id,
                MissionIndex = mission.Id,
                Difficulty = difficulty,
                Stage = CampaignNodeStage.LandingZone
            };
            flow.Validate();
            ActiveNodeFlowJson = GamePayloadJson.Serialize(flow);
            GlobalManager.Instance.CurrentMissionIndex = mission.Id;
            SceneTransitionManager.Instance.TransitionToCampaignLandingZone();
        }

        public void CompleteCampaignBonusStage(bool success, int score, int scrap)
        {
            CampaignNodeFlowPayload flow = ReadActiveFlow();
            if (flow.Stage != CampaignNodeStage.Bonus)
                throw new System.InvalidOperationException("Campaign bonus phase completed out of sequence.");

            flow.BonusScore = checked(flow.BonusScore + score);
            flow.BonusScrap = checked(flow.BonusScrap + scrap);
            flow.Stage = CampaignNodeStage.LandingZone;
            ActiveNodeFlowJson = GamePayloadJson.Serialize(flow);

            var result = new MissionResultPayload
            {
                Mode = "campaign_bonus",
                MissionId = flow.MissionIndex,
                CampaignNodeId = flow.NodeId,
                Success = success,
                Score = score,
                Scrap = scrap
            };
            result.Validate();
            GlobalManager.Instance.RecordMissionResultJson(GamePayloadJson.Serialize(result));
        }

        public void StartSelectedTacticalMission()
        {
            CampaignNodeFlowPayload flow = ReadActiveFlow();
            if (flow.Stage != CampaignNodeStage.LandingZone)
                throw new System.InvalidOperationException("Tactical mission can only start from the landing zone.");

            CampaignNode node = GetNode(flow.NodeId)
                ?? throw new InvalidOperationException($"Campaign node {flow.NodeId} is unavailable.");
            MissionData mission = GetMissionForNode(node)
                ?? throw new InvalidOperationException(
                    $"Campaign node {node.Id} has no valid mission '{node.MissionId}'.");
            if (mission.Id != flow.MissionIndex ||
                (node.Type == CampaignNodeType.Boss &&
                 !string.Equals(node.BossId, mission.BossId, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException(
                    $"Campaign node {node.Id} does not match the selected boss mission.");
            }

            flow.Stage = CampaignNodeStage.TacticalMission;
            ActiveNodeFlowJson = GamePayloadJson.Serialize(flow);
            GlobalManager.Instance.CampaignDifficulty = flow.Difficulty;
            GlobalManager.Instance.StartMission(mission.Id);
            SceneTransitionManager.Instance.TransitionToMission(mission.Id);
            GD.Print($"[CampaignManager] Deploying node {node.Id} with boss '{mission.BossId}'.");
        }

        public void CompleteTacticalMission(bool success, int score, int scrap, int waveReached)
        {
            CampaignNodeFlowPayload? flow = null;
            if (!string.IsNullOrEmpty(ActiveNodeFlowJson))
            {
                flow = ReadActiveFlow();
                if (flow.Stage != CampaignNodeStage.TacticalMission)
                    throw new System.InvalidOperationException("Tactical mission result arrived out of sequence.");
            }

            int missionId = flow?.MissionIndex ?? GlobalManager.Instance.CurrentMissionIndex;
            int nodeId = flow?.NodeId ?? -1;
            var result = new MissionResultPayload
            {
                Mode = "campaign",
                MissionId = missionId,
                CampaignNodeId = nodeId,
                Success = success,
                Score = score,
                Scrap = scrap,
                WaveReached = waveReached
            };
            result.Validate();
            GlobalManager.Instance.RecordMissionResultJson(GamePayloadJson.Serialize(result));

            if (success)
                CompleteNode(missionId);

            ActiveNodeFlowJson = string.Empty;
        }

        public void CancelActiveNodeFlow()
        {
            ActiveNodeFlowJson = string.Empty;
        }

        private CampaignNodeFlowPayload ReadActiveFlow()
        {
            if (string.IsNullOrWhiteSpace(ActiveNodeFlowJson))
                throw new System.InvalidOperationException("No campaign node sequence is active.");
            CampaignNodeFlowPayload flow = GamePayloadJson.Deserialize<CampaignNodeFlowPayload>(ActiveNodeFlowJson);
            flow.Validate();
            return flow;
        }

        public bool CompleteSelectedVehicleBonusNode(bool success)
        {
            if (!_vehicleBonusNodeActive)
                return false;

            _vehicleBonusNodeActive = false;
            CampaignNode? node = GetNode(CurrentNodeId);
            if (node is null ||
                node.Type is not (CampaignNodeType.VehicleBonus or CampaignNodeType.InterdimensionalRun))
            {
                GD.PushError("[CampaignManager] Active vehicle bonus node is missing or has the wrong type.");
                return true;
            }

            if (success)
                CompleteOptionalNode(node);

            return true;
        }

        private void StartCampaignMission(CampaignNode node)
        {
            var mission = GetMissionForNode(node);
            if (mission == null)
            {
                GD.PushError($"[CampaignManager] Node {node.Id} has no valid mission '{node.MissionId}'.");
                return;
            }

            GlobalManager.Instance.StartMission(mission.Id);
            SceneTransitionManager.Instance.TransitionToMission(mission.Id);
        }

        private MissionData? GetMissionForNode(CampaignNode node)
        {
            var syncManager = JSONSyncManager.Instance;
            if (syncManager == null) return null;

            var mission = syncManager.GetMissionByCampaignId(node.MissionId);
            if (mission != null) return mission;

            return int.TryParse(node.MissionId, out var missionIndex)
                ? syncManager.GetMission(missionIndex)
                : null;
        }

        public void CompleteNode(int missionId)
        {
            var mission = JSONSyncManager.Instance?.GetMission(missionId);
            var campaignNodeId = mission != null && int.TryParse(mission.CampaignNode, out var parsedNodeId)
                ? parsedNodeId
                : missionId;
            var node = GetNode(campaignNodeId);
            if (node == null) return;

            node.IsCompleted = true;
            JSONSyncManager.Instance?.SetMissionCompleted(missionId, true);
            CompleteMapNode(node);

            GD.Print($"[CampaignManager] Node {campaignNodeId} completed — {Nodes.Values.Count(n => n.IsCompleted)}/{Nodes.Count} total.");
        }

        private void CompleteMapNode(CampaignNode node)
        {
            node.IsCompleted = true;
            foreach (var connectionId in node.Connections)
            {
                var connectedNode = GetNode(connectionId);
                if (connectedNode != null)
                    connectedNode.IsUnlocked = true;
            }

            int completed = Nodes.Values.Count(n => n.IsCompleted);
            EmitSignal(SignalName.CampaignProgress, completed, Nodes.Count);
            EmitSignal(SignalName.CampaignMapUpdated);
        }

        public float GetProgress()
        {
            if (Nodes.Count == 0) return 0f;
            return (float)Nodes.Values.Count(n => n.IsCompleted) / Nodes.Count;
        }
    }
}
