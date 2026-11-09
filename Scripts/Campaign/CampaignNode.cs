using Godot;

namespace Sinerys.Vision.Campaign
{
    [GlobalClass]
    public partial class CampaignNode : Resource
    {
        [Export] public int Id { get; set; }
        [Export] public string Name { get; set; } = string.Empty;
        [Export] public CampaignNodeType Type { get; set; } = CampaignNodeType.Combat;
        [Export] public Vector2I MapPosition { get; set; }
        [Export] public Godot.Collections.Array<int> Connections { get; set; } = new();
        [Export] public bool IsUnlocked { get; set; }
        [Export] public bool IsCompleted { get; set; }
        [Export] public string MissionId { get; set; } = string.Empty;
        [Export] public string BossId { get; set; } = string.Empty;
        [Export] public string BiomeId { get; set; } = string.Empty;
        [Export] public string BossMechanic { get; set; } = string.Empty;
        [Export] public Color BossColor { get; set; } = Colors.White;
    }
}
