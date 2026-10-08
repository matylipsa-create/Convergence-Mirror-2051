using Godot;
using Sinerys.Vision.Progression;

namespace Sinerys.Vision.Progression.UI;

[GlobalClass]
public partial class MutagenHUDController : Control
{
    [Export] public NodePath EveBarPath { get; set; } = new("EvePanel/EveBar");
    [Export] public NodePath EveLabelPath { get; set; } = new("EvePanel/EveLabel");
    [Export] public NodePath IconLabelPath { get; set; } = new("ActivePanel/MutagenIcon");
    [Export] public NodePath ActiveLabelPath { get; set; } = new("ActivePanel/Identity/ActiveMutagen");
    [Export] public NodePath LevelLabelPath { get; set; } = new("ActivePanel/Identity/MasteryLevel");
    [Export] public NodePath CooldownRingPath { get; set; } = new("ActivePanel/CooldownRing");
    [Export] public NodePath CooldownLabelPath { get; set; } =
        new("ActivePanel/CooldownRing/CooldownValue");

    private ProgressBar? _eveBar;
    private Label? _eveLabel;
    private Label? _iconLabel;
    private Label? _activeLabel;
    private Label? _levelLabel;
    private Label? _cooldownLabel;
    private MutagenCooldownRing? _cooldownRing;
    private MutagenSystem? _system;
    private string _shownMutagenId = string.Empty;
    private int _lastCooldownTenths = int.MinValue;
    private int _lastEveCurrent = int.MinValue;
    private int _lastEveMaximum = int.MinValue;

    public override void _Ready()
    {
        _eveBar = GetNodeOrNull<ProgressBar>(EveBarPath);
        _eveLabel = GetNodeOrNull<Label>(EveLabelPath);
        _iconLabel = GetNodeOrNull<Label>(IconLabelPath);
        _activeLabel = GetNodeOrNull<Label>(ActiveLabelPath);
        _levelLabel = GetNodeOrNull<Label>(LevelLabelPath);
        _cooldownRing = GetNodeOrNull<MutagenCooldownRing>(CooldownRingPath);
        _cooldownLabel = GetNodeOrNull<Label>(CooldownLabelPath);
        if (_eveBar is null || _eveLabel is null || _iconLabel is null ||
            _activeLabel is null || _levelLabel is null || _cooldownRing is null ||
            _cooldownLabel is null)
        {
            throw new System.InvalidOperationException("MutagenHUD is missing required controls.");
        }

        _system = GetNode<MutagenSystem>("/root/MutagenSystem");
        _system.EveChanged += OnEveChanged;
        _system.ActiveMutagenChanged += OnActiveMutagenChanged;
        _system.MutagenLevelUp += OnMutagenLevelUp;
        _system.MutagenCooldownChanged += OnMutagenCooldownChanged;
        OnEveChanged(_system.CurrentEve, _system.MaxEve);
        OnActiveMutagenChanged(_system.ActiveMutagenId, _system.ActiveMutagenId.Length == 0
            ? 1
            : _system.GetLevel(_system.ActiveMutagenId));
    }

    public override void _ExitTree()
    {
        if (_system is null || !GodotObject.IsInstanceValid(_system))
            return;

        _system.EveChanged -= OnEveChanged;
        _system.ActiveMutagenChanged -= OnActiveMutagenChanged;
        _system.MutagenLevelUp -= OnMutagenLevelUp;
        _system.MutagenCooldownChanged -= OnMutagenCooldownChanged;
    }

    private void OnMutagenCooldownChanged(string mutagenId, float remaining, float duration)
    {
        if (mutagenId != _shownMutagenId)
            return;

        UpdateCooldownDisplay(remaining, duration);
    }

    private void UpdateCooldownDisplay(float remaining, float duration)
    {
        float progress = duration > 0.0f ? 1.0f - remaining / duration : 1.0f;
        _cooldownRing?.SetProgress(progress);
        if (_cooldownLabel is null)
            return;

        int cooldownTenths = remaining > 0.0f
            ? Mathf.RoundToInt(remaining * 10.0f)
            : -1;
        if (cooldownTenths == _lastCooldownTenths)
            return;

        _lastCooldownTenths = cooldownTenths;
        _cooldownLabel.Text = cooldownTenths < 0
            ? "READY"
            : $"{cooldownTenths / 10.0f:0.0}s";
    }

    private void OnEveChanged(float current, float maximum)
    {
        if (_eveBar is null || _eveLabel is null)
            return;

        _eveBar.MaxValue = maximum;
        _eveBar.Value = current;
        int displayedCurrent = Mathf.RoundToInt(current);
        int displayedMaximum = Mathf.RoundToInt(maximum);
        if (displayedCurrent == _lastEveCurrent &&
            displayedMaximum == _lastEveMaximum)
        {
            return;
        }

        _lastEveCurrent = displayedCurrent;
        _lastEveMaximum = displayedMaximum;
        _eveLabel.Text = $"EVE  {displayedCurrent}/{displayedMaximum}";
    }

    private void OnActiveMutagenChanged(string mutagenId, int level)
    {
        _shownMutagenId = mutagenId;
        if (mutagenId.Length == 0 || _system is null)
        {
            _lastCooldownTenths = int.MinValue;
            _iconLabel!.Text = "◇";
            _activeLabel!.Text = "NO MUTAGEN";
            _levelLabel!.Text = "MASTERY  -";
            _cooldownRing!.SetProgress(1.0f);
            _cooldownLabel!.Text = "READY";
            return;
        }

        MutagenDefinition definition = _system.GetDefinition(mutagenId);
        _iconLabel!.Text = GetIcon(mutagenId);
        _activeLabel!.Text = definition.Name.ToUpperInvariant();
        _levelLabel!.Text = $"MASTERY  {level}/5";
        _lastCooldownTenths = int.MinValue;
        UpdateCooldownDisplay(
            _system.GetCooldownRemaining(mutagenId),
            definition.Cooldown);
    }

    private void OnMutagenLevelUp(string mutagenId, int newLevel)
    {
        if (mutagenId == _shownMutagenId && _levelLabel is not null)
            _levelLabel.Text = $"MASTERY  {newLevel}/5";
    }

    private static string GetIcon(string mutagenId) => mutagenId switch
    {
        "mutagen_regeneration" => "+",
        "mutagen_strength" => "STR",
        "mutagen_speed" => "SPD",
        "mutagen_perception" => "EYE",
        "mutagen_anomaly" => "Ø",
        _ => "?"
    };
}
