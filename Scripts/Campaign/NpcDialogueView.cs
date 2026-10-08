using Godot;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;
using Orchestrator = ConquerOfDarkness.Orchestrator;

namespace Sinerys.Vision.Campaign;

public partial class NpcDialogueView : Control
{
    private MissionResultPayload? _result;
    private Label? _speakerLabel;
    private Label? _messageLabel;
    private Button? _continueButton;
    private Orchestrator _eventBus = null!;

    public override void _Ready()
    {
        _eventBus = Orchestrator.Instance
            ?? throw new System.InvalidOperationException("NPC dialogue requires the Orchestrator event bus.");
        _eventBus.MissionResultPublished += OnMissionResultPublished;
        string resultJson = _eventBus.LastMissionResultJson;
        if (string.IsNullOrWhiteSpace(resultJson))
            throw new System.InvalidOperationException("NPC dialogue requires a recorded mission result.");

        SetMissionResult(resultJson);
        BuildView();
    }

    public override void _ExitTree()
    {
        if (_eventBus is not null && GodotObject.IsInstanceValid(_eventBus))
            _eventBus.MissionResultPublished -= OnMissionResultPublished;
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

        content.AddChild(new Label
        {
            Text = "AFTER-ACTION REPORT",
            HorizontalAlignment = HorizontalAlignment.Center
        });
        _speakerLabel = new Label
        {
            Text = string.Empty,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        content.AddChild(_speakerLabel);
        _messageLabel = new Label
        {
            Text = string.Empty,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(620.0f, 120.0f),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        content.AddChild(_messageLabel);

        _continueButton = new Button
        {
            Text = string.Empty,
            CustomMinimumSize = new Vector2(400.0f, 44.0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter
        };
        _continueButton.Pressed += ContinueCampaign;
        content.AddChild(_continueButton);

        var menuButton = new Button
        {
            Text = "RETURN TO MAIN MENU",
            CustomMinimumSize = new Vector2(400.0f, 40.0f),
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter
        };
        menuButton.Pressed += ReturnToMainMenu;
        content.AddChild(menuButton);
        RefreshDialogue();
    }

    private (string Speaker, string Message) GetDialogue()
    {
        MissionResultPayload result = _result
            ?? throw new System.InvalidOperationException("Mission result is unavailable.");
        string resultSummary = result.Mode == "campaign"
            ? $"SCORE +{result.Score}     SCRAP +{result.Scrap}     WAVES {result.WaveReached}"
            : $"SCORE +{result.Score}     SCRAP +{result.Scrap}";

        if (result.Mode is "campaign_bonus" or "vehicle_bonus")
        {
            string message = result.Success
                ? $"Quartermaster Karn: Good haul. The crew has logged every salvage crate for the next operation.\n\n{resultSummary}"
                : $"Quartermaster Karn: The run went sideways, but we recovered what we could. Regroup and plan the next route.\n\n{resultSummary}";
            return ("QUARTERMASTER KARN", message);
        }

        string tacticalMessage = result.Success
            ? $"Tech Lead Valerie: Mission telemetry is in. Your team secured the objective; I'll turn this data into an advantage for the next deployment.\n\n{resultSummary}"
            : $"Quartermaster Karn: We lost the field, not the campaign. Take a breath, review the route, and head back when you're ready.\n\n{resultSummary}";
        return (result.Success ? "TECH LEAD VALERIE" : "QUARTERMASTER KARN", tacticalMessage);
    }

    private bool IsCampaignBonusAwaitingLandingZone() =>
        _result?.Mode == "campaign_bonus" && CampaignManager.Instance.HasActiveNodeFlow;

    private void OnMissionResultPublished(string payloadJson) => SetMissionResult(payloadJson);

    private void SetMissionResult(string payloadJson)
    {
        MissionResultPayload result = GamePayloadJson.Deserialize<MissionResultPayload>(payloadJson);
        result.Validate();
        _result = result;
        if (_speakerLabel is not null)
            RefreshDialogue();
    }

    private void RefreshDialogue()
    {
        if (_result is null || _speakerLabel is null || _messageLabel is null || _continueButton is null)
            return;

        (string speaker, string message) = GetDialogue();
        _speakerLabel.Text = speaker;
        _messageLabel.Text = message;
        _continueButton.Text = IsCampaignBonusAwaitingLandingZone()
            ? "CONTINUE TO LANDING ZONE"
            : "CONTINUE TO CAMPAIGN MAP";
    }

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
