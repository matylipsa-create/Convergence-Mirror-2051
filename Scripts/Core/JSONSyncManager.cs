using Godot;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.IO;
using System.Linq;
using FileAccess = Godot.FileAccess;

namespace Sinerys.Vision.Core
{
    public class MissionData
    {
        public int Id { get; set; }
        public string MissionId { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public string Type { get; set; } = "combat";
        public string MapScene { get; set; } = "";
        public int Difficulty { get; set; } = 1;
        public int WaveCount { get; set; } = 3;
        public List<string> EnemyTypes { get; set; } = new();
        public string BossId { get; set; } = "";
        public bool HasVehicleBonus { get; set; } = false;
        public string VehicleType { get; set; } = "";
        public List<string> UnlockedBy { get; set; } = new();
        public string Reward { get; set; } = "";
        public string CampaignNode { get; set; } = "";
        public int MapX { get; set; }
        public int MapY { get; set; }
        public bool IsCompleted { get; set; } = false;
        public bool IsUnlocked { get; set; } = false;

        [JsonExtensionData]
        public Dictionary<string, JsonElement> AdditionalData { get; set; } = new();
    }

    public class CampaignJSON
    {
        public int SchemaVersion { get; set; } = 1;
        public string CampaignId { get; set; } = "";
        public string CampaignName { get; set; } = "";
        public int TotalNodes { get; set; }
        public int StartNodeId { get; set; }
        public int FinalNodeId { get; set; }
        public List<CampaignNodeData> Nodes { get; set; } = new();
        public string Version { get; set; } = "1.0.0";
        public int TotalMissions { get; set; } = 30;
        public List<MissionData> Missions { get; set; } = new();

        [JsonExtensionData]
        public Dictionary<string, JsonElement> AdditionalData { get; set; } = new();
    }

    public class CampaignNodeData
    {
        public int Id { get; set; }
        public string Name { get; set; } = "";
        public string Type { get; set; } = "";
        public CampaignMapPositionData MapPosition { get; set; } = new();
        public List<int> Connections { get; set; } = new();
        public bool IsUnlocked { get; set; }
        public bool IsCompleted { get; set; }
        public string? MissionId { get; set; }
    }

    public class CampaignMapPositionData
    {
        public int X { get; set; }
        public int Y { get; set; }
    }

    public partial class JSONSyncManager : Node
    {
        public static JSONSyncManager? Instance { get; private set; }

        private static readonly JsonSerializerOptions CampaignReadOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly JsonSerializerOptions CampaignWriteOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        };

        private string _jsonPath = "res://Data/Json/campaign.json";
        private string _configPath = "res://Data/Configs/";

        public CampaignJSON Campaign { get; private set; } = new();
        public Godot.Collections.Dictionary<string, Variant> Configs { get; private set; } = new();

        [Signal] public delegate void CampaignLoadedEventHandler(int missionCount);
        [Signal] public delegate void MissionSyncedEventHandler(int missionId, bool completed);

        public override void _Ready()
        {
            Instance = this;
            LoadCampaign();
            LoadConfigs();
            GD.Print($"[JSONSyncManager] Ready — {Campaign.Missions.Count} missions synced.");
        }

        public void LoadCampaign()
        {
            var fileAccess = FileAccess.Open(_jsonPath, FileAccess.ModeFlags.Read);
            if (fileAccess == null)
            {
                GD.PrintErr($"[JSONSyncManager] Cannot load campaign.json at {_jsonPath}");
                return;
            }
            string jsonText = fileAccess.GetAsText();
            fileAccess.Close();

            Campaign = JsonSerializer.Deserialize<CampaignJSON>(jsonText, CampaignReadOptions) ?? new CampaignJSON();

            foreach (var m in Campaign.Missions)
            {
                if (Campaign.Nodes.Count == 0 && m.Id == 0)
                    m.IsUnlocked = true;
            }

            EmitSignal(SignalName.CampaignLoaded, Campaign.Missions.Count);
        }

        public void LoadConfigs()
        {
            var dir = DirAccess.Open(_configPath);
            if (dir == null) return;
            dir.ListDirBegin();
            string fileName = dir.GetNext();
            while (fileName != "")
            {
                if (fileName.EndsWith(".json"))
                {
                    var fa = FileAccess.Open(_configPath + fileName, FileAccess.ModeFlags.Read);
                    if (fa != null)
                    {
                        string text = fa.GetAsText();
                        fa.Close();
                        var json = new Json();
                        var err = json.Parse(text);
                        if (err == Error.Ok)
                            Configs[fileName.GetBaseName()] = json.Data;
                    }
                }
                fileName = dir.GetNext();
            }
            dir.ListDirEnd();
        }

        public MissionData? GetMission(int index)
        {
            if (index < 0 || index >= Campaign.Missions.Count) return null;
            return Campaign.Missions[index];
        }

        public MissionData? GetMissionByCampaignId(string missionId)
        {
            return Campaign.Missions.Find(m => m.MissionId == missionId);
        }

        public List<MissionData> GetAllMissions() => Campaign.Missions;

        public void SetMissionCompleted(int missionId, bool completed)
        {
            var mission = Campaign.Missions.FirstOrDefault(m => m.Id == missionId);
            if (mission == null) return;
            mission.IsCompleted = completed;
            if (completed)
            {
                var campaignNode = FindCampaignNodeForMission(mission);
                if (campaignNode != null)
                {
                    CompleteCampaignNode(campaignNode);
                }
                else
                {
                    var next = Campaign.Missions.FirstOrDefault(m => m.Id == missionId + 1);
                    if (next != null) next.IsUnlocked = true;
                }
            }
            EmitSignal(SignalName.MissionSynced, missionId, completed);
            SaveCampaign();
        }

        public void CompleteCampaignNode(int campaignNodeId)
        {
            var campaignNode = Campaign.Nodes.Find(node => node.Id == campaignNodeId);
            if (campaignNode == null) return;

            CompleteCampaignNode(campaignNode);
            SaveCampaign();
        }

        private void CompleteCampaignNode(CampaignNodeData campaignNode)
        {
            campaignNode.IsCompleted = true;
            foreach (var connectedNodeId in campaignNode.Connections)
            {
                var connectedNode = Campaign.Nodes.Find(node => node.Id == connectedNodeId);
                if (connectedNode == null) continue;

                connectedNode.IsUnlocked = true;
                var connectedMission = Campaign.Missions.Find(mission => mission.MissionId == connectedNode.MissionId);
                if (connectedMission != null)
                    connectedMission.IsUnlocked = true;
            }
        }

        private CampaignNodeData? FindCampaignNodeForMission(MissionData mission)
        {
            if (int.TryParse(mission.CampaignNode, out var campaignNodeId))
                return Campaign.Nodes.Find(node => node.Id == campaignNodeId);

            return Campaign.Nodes.Find(node => node.MissionId == mission.MissionId);
        }

        public void SaveCampaign()
        {
            string jsonText = JsonSerializer.Serialize(Campaign, CampaignWriteOptions);
            var fa = FileAccess.Open(_jsonPath, FileAccess.ModeFlags.Write);
            if (fa != null)
            {
                fa.StoreString(jsonText);
                fa.Close();
                GD.Print("[JSONSyncManager] Campaign saved.");
            }
        }

        public Godot.Collections.Array<int> GetUnlockedMissionIds()
        {
            var result = new Godot.Collections.Array<int>();
            foreach (var m in Campaign.Missions)
                if (m.IsUnlocked && !m.IsCompleted)
                    result.Add(m.Id);
            return result;
        }

        public Variant GetConfig(string configName)
        {
            return Configs.GetValueOrDefault(configName, new Variant());
        }
    }
}
