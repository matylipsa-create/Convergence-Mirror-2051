using Godot;
using System.Collections.Generic;
using ConquerOfDarkness;
using Sinerys.Vision.Core;
using Sinerys.Vision.Core.Payloads;

namespace Sinerys.Vision.Modes.Horde;

public partial class PermanentHordeRewardPanel : CanvasLayer
{
    private PermanentBossRewardPayload? _reward;
    private Control? _overlay;
    private Label? _rankSummary;
    private Label? _rewardTitle;
    private readonly Dictionary<string, Button> _upgradeButtons = new();
    private Orchestrator _eventBus = null!;

    [Signal]
    public delegate void UpgradeAppliedEventHandler();

    [Signal]
    public delegate void RewardOpenedEventHandler();

    public override void _Ready()
    {
        ProcessMode = Node.ProcessModeEnum.Always;
        BuildPanel();
        Visible = false;
        _eventBus = Orchestrator.Instance
            ?? throw new System.InvalidOperationException("Horde reward panel requires the Orchestrator event bus.");
        _eventBus.PermanentBossRewardPublished += OnPermanentBossRewardPublished;
        OpenPendingReward();
    }

    public override void _ExitTree()
    {
        if (_eventBus is not null && GodotObject.IsInstanceValid(_eventBus))
            _eventBus.PermanentBossRewardPublished -= OnPermanentBossRewardPublished;
    }

    private void OpenPendingReward()
    {
        PermanentBossRewardPayload? reward = GlobalManager.Instance.GetPendingHordeUpgradeReward();
        if (reward is null || _reward?.RewardId == reward.RewardId)
            return;

        _reward = reward;
        UpdateRankSummary();
        _rewardTitle!.Text = $"BOSS MILESTONE: WAVE {reward.HighestWave}";
        Visible = true;
        EmitSignal(SignalName.RewardOpened);
    }

    private void OnPermanentBossRewardPublished(string payloadJson)
    {
        PermanentBossRewardPayload reward =
            GamePayloadJson.Deserialize<PermanentBossRewardPayload>(payloadJson);
        reward.Validate();
        if (reward.Mode != "horde" || reward.HighestWave <= 0 || reward.HighestWave % 100 != 0)
            return;

        UpdateRankSummary();
        if (_reward?.RewardId == reward.RewardId && !string.IsNullOrEmpty(reward.PassiveUpgradeId))
            return;

        OpenPendingReward();
    }

    private void BuildPanel()
    {
        _overlay = new ColorRect
        {
            Color = new Color(0.01f, 0.02f, 0.035f, 0.9f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        _overlay.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_overlay);

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _overlay.AddChild(center);

        var panel = new PanelContainer { CustomMinimumSize = new Vector2(660.0f, 420.0f) };
        center.AddChild(panel);

        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 12);
        panel.AddChild(content);
        _rewardTitle = new Label
        {
            Text = "HORDE BOSS DEFEATED",
            HorizontalAlignment = HorizontalAlignment.Center
        };
        content.AddChild(_rewardTitle);
        content.AddChild(new Label
        {
            Text = "Choose one permanent field upgrade. It applies to your player in every mode.",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        _rankSummary = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        content.AddChild(_rankSummary);
        AddUpgradeButton(content, "vitality", "VETERAN VITALITY", "+10 maximum health per rank.");
        AddUpgradeButton(content, "weapon_calibration", "WEAPON CALIBRATION", "+5% weapon damage per rank.");
        AddUpgradeButton(content, "field_training", "FIELD TRAINING", "+3% movement speed per rank.");
    }

    private void AddUpgradeButton(VBoxContainer content, string upgradeId, string title, string description)
    {
        var button = new Button
        {
            Text = $"{title} — {description}",
            CustomMinimumSize = new Vector2(580.0f, 48.0f)
        };
        button.Pressed += () => ApplyUpgrade(upgradeId);
        content.AddChild(button);
        _upgradeButtons.Add(upgradeId, button);
    }

    private void UpdateRankSummary()
    {
        GlobalManager global = GlobalManager.Instance;
        int vitalityRank = global.GetPermanentHordeUpgradeRank("vitality");
        int weaponRank = global.GetPermanentHordeUpgradeRank("weapon_calibration");
        int trainingRank = global.GetPermanentHordeUpgradeRank("field_training");
        _rankSummary!.Text =
            $"VITALITY {vitalityRank}/10   WEAPON {weaponRank}/10   TRAINING {trainingRank}/10";
        _upgradeButtons["vitality"].Disabled = vitalityRank >= 10;
        _upgradeButtons["weapon_calibration"].Disabled = weaponRank >= 10;
        _upgradeButtons["field_training"].Disabled = trainingRank >= 10;
    }

    private void ApplyUpgrade(string upgradeId)
    {
        PermanentBossRewardPayload reward = _reward
            ?? throw new System.InvalidOperationException("No Horde reward is open.");
        GlobalManager.Instance.ApplyPermanentHordeUpgrade(reward.RewardId, upgradeId);
        _reward = null;
        Visible = false;
        EmitSignal(SignalName.UpgradeApplied);
        OpenPendingReward();
    }
}
