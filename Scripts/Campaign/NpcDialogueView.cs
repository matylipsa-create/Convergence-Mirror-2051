using Godot;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;

namespace Sinerys.Vision.Campaign;

public partial class NpcDialogueView : Control
{
    private MissionResultPayload _result = null!;

    public override void _Ready()
    {
        string resultJson = GlobalManager.Instance.LastMissionResultJson;
        if (string.IsNullOrWhiteSpace(resultJson))
            throw new System.InvalidOperationException("NPC dialogue requires a recorded mission result.");

        _result = GamePayloadJson.Deserialize<MissionResultPayload>(resultJson);
        _result.Validate();
        BuildView();
    }

    private void BuildView()
    {
        var background = new ColorRect
        {
            Color = new Color(0.018f, 0.028f, 0.045f, 1.0f),
            MouseFilter = MouseFilterEnum.Stop
        };
        background.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(background);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(680.0f, 360.0f)
        };
        center.AddChild(panel);

        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 18);
        panel.AddChild(content);

        (string speaker, string message) = GetDialogue();
        content.AddChild(new Label
        {
            Text = "AFTER-ACTION REPORT",
            HorizontalAlignment = HorizontalAlignment.Center
        });
        content.AddChild(new Label
        {
            Text = speaker,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        content.AddChild(new Label
        {
            Text = message,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(620.0f, 120.0f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });

        string continueText = IsCampaignBonusAwaitingLandingZone()
            ? "CONTINUE TO LANDING ZONE"
            : "CONTINUE TO CAMPAIGN MAP";
        var continueButton = new Button
        {
            Text = continueText,
            CustomMinimumSize = new Vector2(400.0f, 44.0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter
        };
        continueButton.Pressed += ContinueCampaign;
        content.AddChild(continueButton);

        var menuButton = new Button
        {
            Text = "RETURN TO MAIN MENU",
            CustomMinimumSize = new Vector2(400.0f, 40.0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter
        };
        menuButton.Pressed += ReturnToMainMenu;
        content.AddChild(menuButton);
    }

    private (string Speaker, string Message) GetDialogue()
    {
        string resultSummary = _result.Mode == "campaign"
            ? $"SCORE +{_result.Score}     SCRAP +{_result.Scrap}     WAVES {_result.WaveReached}"
            : $"SCORE +{_result.Score}     SCRAP +{_result.Scrap}";

        if (_result.Mode is "campaign_bonus" or "vehicle_bonus")
        {
            string message = _result.Success
                ? $"Quartermaster Karn: Good haul. The crew has logged every salvage crate for the next operation.\n\n{resultSummary}"
                : $"Quartermaster Karn: The run went sideways, but we recovered what we could. Regroup and plan the next route.\n\n{resultSummary}";
            return ("QUARTERMASTER KARN", message);
        }

        string tacticalMessage = _result.Success
            ? $"Tech Lead Valerie: Mission telemetry is in. Your team secured the objective; I'll turn this data into an advantage for the next deployment.\n\n{resultSummary}"
            : $"Quartermaster Karn: We lost the field, not the campaign. Take a breath, review the route, and head back when you're ready.\n\n{resultSummary}";
        return (_result.Success ? "TECH LEAD VALERIE" : "QUARTERMASTER KARN", tacticalMessage);
    }

    private bool IsCampaignBonusAwaitingLandingZone() =>
        _result.Mode == "campaign_bonus" && CampaignManager.Instance.HasActiveNodeFlow;

    private void ContinueCampaign()
    {
        if (IsCampaignBonusAwaitingLandingZone())
        {
            GlobalManager.Instance.SetMode(GameMode.FFTCampaign);
            GlobalManager.Instance.SetState(GameState.CampaignMap);
            SceneTransitionManager.Instance.TransitionToCampaignLandingZone();
            return;
        }

        GlobalManager.Instance.SetMode(GameMode.FFTCampaign);
        GlobalManager.Instance.SetState(GameState.CampaignMap);
        SceneTransitionManager.Instance.TransitionToCampaignMap();
    }

    private void ReturnToMainMenu()
    {
        CampaignManager.Instance.CancelActiveNodeFlow();
        GlobalManager.Instance.SetState(GameState.MainMenu);
        SceneTransitionManager.Instance.TransitionToMainMenu();
    }
}
