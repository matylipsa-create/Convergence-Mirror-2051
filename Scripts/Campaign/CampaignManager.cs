using Godot;
using System.Collections.Generic;
using System.Linq;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;
using Sinerys.Vision.Vehicles;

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
                GD.PrintErr("[CampaignManager] JSONSyncManager is not available.");
                return;
            }

            var campaign = syncManager.Campaign;
            if (campaign.Nodes.Count > 0)
            {
                foreach (var nodeData in campaign.Nodes)
                {
                    var mission = nodeData.MissionId == null
                        ? null
                        : syncManager.GetMissionByCampaignId(nodeData.MissionId);
                    var node = new CampaignNode
                    {
                        Id = nodeData.Id,
                        Name = nodeData.Name,
                        Type = GetNodeType(nodeData.Type, mission),
                        MapPosition = new Vector2I(nodeData.MapPosition.X, nodeData.MapPosition.Y),
                        IsUnlocked = nodeData.IsUnlocked,
                        IsCompleted = nodeData.IsCompleted,
                        MissionId = nodeData.MissionId ?? ""
                    };

                    foreach (var connectionId in nodeData.Connections)
                        node.Connections.Add(connectionId);

                    Nodes[node.Id] = node;
                }

                foreach (var node in Nodes.Values)
                {
                    foreach (var connectionId in node.Connections)
                    {
                        if (!Nodes.ContainsKey(connectionId))
                            GD.PushError($"[CampaignManager] Node {node.Id} references missing node {connectionId}.");
                    }
                }

                return;
            }

            BuildCampaignMapFromMissions(campaign.Missions);
        }

        private void BuildCampaignMapFromMissions(IReadOnlyList<MissionData> missions)
        {
            if (missions.Count == 0)
            {
                GD.PrintErr("[CampaignManager] Campaign has no nodes or missions.");
                return;
            }

            for (var index = 0; index < missions.Count; index++)
            {
                var mission = missions[index];
                var node = new CampaignNode
                {
                    Id = mission.Id,
                    Name = mission.Name,
                    Type = GetNodeType(mission.Type, mission),
                    MapPosition = new Vector2I(mission.MapX, mission.MapY),
                    IsUnlocked = mission.IsUnlocked,
                    IsCompleted = mission.IsCompleted,
                    MissionId = string.IsNullOrEmpty(mission.MissionId)
                        ? mission.Id.ToString()
                        : mission.MissionId
                };

                if (index + 1 < missions.Count)
                    node.Connections.Add(missions[index + 1].Id);

                Nodes[node.Id] = node;
            }
        }

        private static CampaignNodeType GetNodeType(string type, MissionData? mission = null)
        {
            return type switch
            {
                "Start" => CampaignNodeType.Start,
                "Battle" => CampaignNodeType.Combat,
                "Boss" => CampaignNodeType.Boss,
                "Event" => CampaignNodeType.Event,
                "Shop" => CampaignNodeType.Shop,
                "Camp" => CampaignNodeType.Camp,
                "Breach" => CampaignNodeType.Breach,
                "Bonus" when mission?.VehicleType == "vehicle_interdimensional" => CampaignNodeType.InterdimensionalRun,
                "Bonus" => CampaignNodeType.VehicleBonus,
                "boss" => CampaignNodeType.Boss,
                "vehicle" when mission?.VehicleType == "vehicle_interdimensional" => CampaignNodeType.InterdimensionalRun,
                "vehicle" => CampaignNodeType.VehicleBonus,
                "interdimensional_run" => CampaignNodeType.InterdimensionalRun,
                "story" => CampaignNodeType.Story,
                "hub" => CampaignNodeType.Hub,
                _ => CampaignNodeType.Combat
            };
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
                    GlobalManager.Instance.OpenShelterCamp();
                    SceneTransitionManager.Instance.TransitionToShelterCamp();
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
                Stage = CampaignNodeStage.Bonus
            };
            flow.Validate();
            ActiveNodeFlowJson = GamePayloadJson.Serialize(flow);
            GlobalManager.Instance.CurrentMissionIndex = mission.Id;
            VehicleManager vehicleManager = VehicleManager.Instance
                ?? throw new System.InvalidOperationException("VehicleManager is required for the campaign bonus phase.");
            vehicleManager.SetReturnToShelterAfterStage(false);
            vehicleManager.ConfigureNextStageDuration(30.0f);
            GlobalManager.Instance.StartVehicleBonus();
            SceneTransitionManager.Instance.TransitionToVehicleBonus();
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

            flow.Stage = CampaignNodeStage.TacticalMission;
            ActiveNodeFlowJson = GamePayloadJson.Serialize(flow);
            GlobalManager.Instance.CampaignDifficulty = flow.Difficulty;
            GlobalManager.Instance.StartMission(flow.MissionIndex);
            SceneTransitionManager.Instance.TransitionToMission(flow.MissionIndex);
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
