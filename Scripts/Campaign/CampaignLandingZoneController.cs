using Godot;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;

namespace Sinerys.Vision.Campaign;

public partial class CampaignLandingZoneController : Control
{
    public override void _Ready()
    {
        CampaignManager campaign = CampaignManager.Instance;
        if (string.IsNullOrWhiteSpace(campaign.ActiveNodeFlowJson))
            throw new System.InvalidOperationException("Landing zone requires an active campaign node payload.");

        CampaignNodeFlowPayload flow =
            GamePayloadJson.Deserialize<CampaignNodeFlowPayload>(campaign.ActiveNodeFlowJson);
        flow.Validate();
        if (flow.Stage != CampaignNodeStage.LandingZone)
            throw new System.InvalidOperationException("Landing zone received a campaign payload for a different phase.");

        CampaignNode node = campaign.GetNode(flow.NodeId)
            ?? throw new System.InvalidOperationException($"Campaign node {flow.NodeId} is unavailable.");

        var layout = new VBoxContainer
        {
            AnchorLeft = 0.5f,
            AnchorTop = 0.5f,
            AnchorRight = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -220.0f,
            OffsetTop = -120.0f,
            OffsetRight = 220.0f,
            OffsetBottom = 120.0f,
            Alignment = BoxContainer.AlignmentMode.Center
        };
        layout.AddThemeConstantOverride("separation", 14);
        AddChild(layout);

        layout.AddChild(new Label
        {
            Text = "LANDING ZONE",
            HorizontalAlignment = HorizontalAlignment.Center
        });
        layout.AddChild(new Label
        {
            Text = $"{node.Name}  //  NODE {flow.NodeId}",
            HorizontalAlignment = HorizontalAlignment.Center
        });
        layout.AddChild(new Label
        {
            Text = $"DIFFICULTY {flow.Difficulty}    BONUS SCORE {flow.BonusScore}    SCRAP {flow.BonusScrap}",
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var deployButton = new Button
        {
            Text = "DEPLOY TO TACTICAL MISSION",
            CustomMinimumSize = new Vector2(360.0f, 48.0f)
        };
        deployButton.Pressed += campaign.StartSelectedTacticalMission;
        layout.AddChild(deployButton);

        var returnButton = new Button
        {
            Text = "RETURN TO CAMPAIGN MAP",
            CustomMinimumSize = new Vector2(360.0f, 42.0f)
        };
        returnButton.Pressed += () =>
        {
            campaign.CancelActiveNodeFlow();
            GlobalManager.Instance.SetMode(GameMode.FFTCampaign);
            GlobalManager.Instance.SetState(GameState.CampaignMap);
            SceneTransitionManager.Instance.TransitionToCampaignMap();
        };
        layout.AddChild(returnButton);
    }
}
