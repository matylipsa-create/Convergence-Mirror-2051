using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class ShelterManagementPanel : Control
{
    [Signal]
    public delegate void ClosedEventHandler();

    private CampaignDirector? _campaign;
    private Label _summary = null!;
    private VBoxContainer _squadList = null!;
    private OptionButton _memberSelector = null!;
    private OptionButton _weaponSelector = null!;
    private OptionButton _gadgetSelector = null!;
    private OptionButton _recruitSelector = null!;
    private Label _status = null!;

    public override void _Ready()
    {
        BuildInterface();
        _campaign = CampaignDirector.Instance;
        if (_campaign is null)
        {
            GD.PushError("Shelter panel requires the CampaignDirector autoload child.");
            return;
        }

        _campaign.CampaignStateChanged += OnCampaignStateChanged;
        Refresh();
    }

    public override void _ExitTree()
    {
        if (_campaign is not null && GodotObject.IsInstanceValid(_campaign))
        {
            _campaign.CampaignStateChanged -= OnCampaignStateChanged;
        }
    }

    public void Open()
    {
        Visible = true;
        Refresh();
    }

    public void Close()
    {
        Visible = false;
        EmitSignal(SignalName.Closed);
    }

    private void BuildInterface()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;

        ColorRect backdrop = new()
        {
            Color = new Color(0.015f, 0.025f, 0.035f, 0.82f),
            MouseFilter = MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backdrop);

        CenterContainer center = new();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);

        PanelContainer panel = new()
        {
            CustomMinimumSize = new Vector2(720.0f, 540.0f)
        };
        StyleBoxFlat panelStyle = new()
        {
            BgColor = new Color(0.045f, 0.075f, 0.09f, 0.98f),
            BorderColor = new Color(0.24f, 0.72f, 0.66f),
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8
        };
        panel.AddThemeStyleboxOverride("panel", panelStyle);
        center.AddChild(panel);

        MarginContainer margins = new();
        margins.AddThemeConstantOverride("margin_left", 28);
        margins.AddThemeConstantOverride("margin_top", 24);
        margins.AddThemeConstantOverride("margin_right", 28);
        margins.AddThemeConstantOverride("margin_bottom", 24);
        panel.AddChild(margins);

        VBoxContainer layout = new();
        layout.AddThemeConstantOverride("separation", 12);
        margins.AddChild(layout);

        HBoxContainer heading = new();
        layout.AddChild(heading);
        Label title = new()
        {
            Text = "SHELTER // SQUAD COMMAND",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        title.AddThemeColorOverride("font_color", new Color(0.36f, 0.95f, 0.79f));
        title.AddThemeFontSizeOverride("font_size", 24);
        heading.AddChild(title);
        Button closeButton = new()
        {
            Text = $"CLOSE  [{UserSettingsManager.Instance.GetKeyBinding("shelter_menu")}]"
        };
        closeButton.Pressed += Close;
        heading.AddChild(closeButton);

        _summary = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _summary.AddThemeColorOverride("font_color", new Color(0.78f, 0.87f, 0.89f));
        layout.AddChild(_summary);
        layout.AddChild(new HSeparator());

        Label rosterHeading = new()
        {
            Text = "ACTIVE ROSTER  //  FOUR-OPERATOR CAP"
        };
        rosterHeading.AddThemeColorOverride("font_color", new Color(0.95f, 0.7f, 0.31f));
        layout.AddChild(rosterHeading);

        _squadList = new VBoxContainer();
        _squadList.AddThemeConstantOverride("separation", 5);
        layout.AddChild(_squadList);

        layout.AddChild(new HSeparator());
        Label kitHeading = new() { Text = "FIELD KIT // WEAPON PART + GADGET" };
        kitHeading.AddThemeColorOverride("font_color", new Color(0.95f, 0.7f, 0.31f));
        layout.AddChild(kitHeading);

        HBoxContainer kitRow = new();
        layout.AddChild(kitRow);
        _memberSelector = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        kitRow.AddChild(_memberSelector);
        _weaponSelector = CreateOptions(
            kitRow, "Standard", "Suppressor", "Extended magazine", "Optic");
        _gadgetSelector = CreateOptions(
            kitRow, "Medkit", "Smoke", "Breach charge", "Recon scanner");
        Button saveKit = new() { Text = "APPLY" };
        saveKit.Pressed += ApplyLoadout;
        kitRow.AddChild(saveKit);

        HBoxContainer recruitRow = new();
        layout.AddChild(recruitRow);
        Label recruitmentHeading = new()
        {
            Text = "RECRUIT",
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        recruitRow.AddChild(recruitmentHeading);
        _recruitSelector = new OptionButton();
        recruitRow.AddChild(_recruitSelector);
        Button recruit = new() { Text = "FILL VACANCY" };
        recruit.Pressed += RecruitSelected;
        recruitRow.AddChild(recruit);

        _status = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _status.AddThemeColorOverride("font_color", new Color(0.36f, 0.95f, 0.79f));
        layout.AddChild(_status);

        Label hint = new()
        {
            Text = $"Campaign saves automatically  •  Press {UserSettingsManager.Instance.GetKeyBinding("shelter_menu")} to return to deployment"
        };
        hint.AddThemeColorOverride("font_color", new Color(0.53f, 0.65f, 0.68f));
        layout.AddChild(hint);
    }

    private OptionButton CreateOptions(HBoxContainer parent, params string[] values)
    {
        OptionButton selector = new();
        foreach (string value in values)
        {
            selector.AddItem(value);
        }

        parent.AddChild(selector);
        return selector;
    }

    private void Refresh()
    {
        if (_campaign is null)
        {
            return;
        }

        _summary.Text =
            $"OPERATION {_campaign.MissionNumber + 1:00}  //  {_campaign.CurrentRegion.ToUpperInvariant()} — {_campaign.CurrentCityBlock.ToUpperInvariant()}\n" +
            $"MORALE {_campaign.Morale:P0}    AGGRESSION {_campaign.EnemyAggression:P0}    RESOURCE SCARCITY {_campaign.ResourceScarcity:P0}    RESISTANCE {_campaign.RegionalResistance:P0}";

        foreach (Node child in _squadList.GetChildren())
        {
            child.QueueFree();
        }

        _memberSelector.Clear();
        int activeIndex = 0;
        foreach (CampaignSquadMember member in _campaign.Roster)
        {
            if (member.IsActive)
            {
                Label memberLine = new()
                {
                    Text = $"•  {member.CallSign,-10}  {member.Role,-10}  {member.WeaponPart}  +  {member.Gadget}"
                };
                memberLine.AddThemeColorOverride("font_color", new Color(0.78f, 0.87f, 0.89f));
                _squadList.AddChild(memberLine);
                _memberSelector.AddItem(member.CallSign);
                _memberSelector.SetItemMetadata(activeIndex++, member.Id);
            }
            else if (member.DiedOnMission > 0)
            {
                Label casualtyLine = new()
                {
                    Text = $"X  {member.CallSign}  -  KIA, operation {member.DiedOnMission}"
                };
                casualtyLine.AddThemeColorOverride("font_color", new Color(0.88f, 0.34f, 0.3f));
                _squadList.AddChild(casualtyLine);
            }
        }

        _recruitSelector.Clear();
        foreach (string recruit in _campaign.AvailableRecruits)
        {
            _recruitSelector.AddItem(recruit);
        }

        bool hasVacancy = _campaign.ActiveSquadSize < 4;
        _recruitSelector.Disabled = !hasVacancy || _campaign.AvailableRecruits.Count == 0;
        _status.Text = $"AVAILABLE RECRUITS: {_campaign.AvailableRecruits.Count}    " +
            $"SQUAD: {_campaign.ActiveSquadSize}/4    " +
            $"LAST REPORT: {(_campaign.MissionHistory.Count > 0 ? "READY" : "NO MISSIONS")}";
    }

    private void ApplyLoadout()
    {
        if (_campaign is null ||
            _memberSelector.ItemCount == 0 ||
            _memberSelector.Selected < 0)
        {
            return;
        }

        string memberId = _memberSelector
            .GetItemMetadata(_memberSelector.Selected)
            .AsString();
        Error result = _campaign.CustomizeLoadout(
            memberId,
            _weaponSelector.GetItemText(_weaponSelector.Selected),
            _gadgetSelector.GetItemText(_gadgetSelector.Selected));
        _status.Text = result == Error.Ok
            ? "LOADOUT SAVED TO CAMPAIGN"
            : $"LOADOUT NOT APPLIED: {result}";
        Refresh();
    }

    private void RecruitSelected()
    {
        if (_campaign is null ||
            _recruitSelector.Selected < 0 ||
            _recruitSelector.ItemCount == 0)
        {
            return;
        }

        string callsign = _recruitSelector.GetItemText(_recruitSelector.Selected);
        Error result = _campaign.Recruit(callsign);
        _status.Text = result == Error.Ok
            ? $"{callsign.ToUpperInvariant()} JOINED THE SQUAD"
            : $"RECRUITMENT NOT AVAILABLE: {result}";
        Refresh();
    }

    private void OnCampaignStateChanged(string stateJson)
    {
        Refresh();
    }
}
