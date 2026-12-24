using System;
using ConquerOfDarkness.Contracts;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class HUDLayer : CanvasLayer
{
    [Signal]
    public delegate void RoleSelectedEventHandler(string roleId);

    [Signal]
    public delegate void ItemUseRequestedEventHandler(string itemId);

    [Signal]
    public delegate void MantisRequestedEventHandler(bool enabled);

    [Export]
    public NodePath TensionLabelPath { get; set; } = new("Overlay/TopLeft_Corner/SquadStatusPanel/TensionValue");

    [Export]
    public NodePath PointsLabelPath { get; set; } = new("Overlay/TopLeft_Corner/SquadStatusPanel/PointsValue");

    [Export]
    public NodePath ScrapLabelPath { get; set; } = new("Overlay/TopLeft_Corner/SquadStatusPanel/ScrapValue");

    [Export]
    public NodePath HealthBarPath { get; set; } = new("Overlay/TopLeft_Corner/SquadStatusPanel/HealthBar");

    [Export]
    public NodePath FatigueBarPath { get; set; } = new("Overlay/TopLeft_Corner/SquadStatusPanel/FatigueBar");

    [Export]
    public NodePath HealthLabelPath { get; set; } = new("Overlay/TopLeft_Corner/SquadStatusPanel/HealthLabel");

    [Export]
    public NodePath FatigueLabelPath { get; set; } = new("Overlay/TopLeft_Corner/SquadStatusPanel/FatigueLabel");

    [Export]
    public NodePath AmmoLabelPath { get; set; } = new("Overlay/BottomRight_Corner/AmmoAndItemsPanel/AmmoValue");

    [Export]
    public NodePath MantisOverlayPath { get; set; } = new("Overlay/MantisVisionOverlay");

    [Export]
    public string MantisShaderPath { get; set; } = "res://Shaders/mantis_vision.gdshader";

    [Export]
    public NodePath ShelterPanelPath { get; set; } = new("ShelterManagementPanel");

    private Label? _tensionLabel;
    private Label? _pointsLabel;
    private Label? _scrapLabel;
    private Label? _healthLabel;
    private Label? _fatigueLabel;
    private Label? _booleanIndicatorLabel;
    private Label? _comboWindowIndicatorLabel;
    private Label? _lastHitTrophyIndicatorLabel;
    private Label? _ammoLabel;
    private Label? _consumablesLabel;
    private ColorRect? _mantisOverlay;
    private Button? _mantisButton;
    private Button? _armorPatchButton;
    private bool _mantisShaderLoadAttempted;
    private ProgressBar? _healthBar;
    private ProgressBar? _fatigueBar;
    private Orchestrator? _orchestrator;
    private ShelterManagementPanel? _shelterPanel;
    private bool _restoreCapturedMouse;
    private PlayerController? _hudPlayer;
    private SceneTree? _sceneTree;
    private byte _lastBooleanIndicators;
    private bool _hasBooleanIndicators;

    public override void _Ready()
    {
        AddToGroup("HUDLayer");
        _tensionLabel = GetNodeOrNull<Label>(TensionLabelPath);
        _pointsLabel = GetNodeOrNull<Label>(PointsLabelPath);
        _scrapLabel = GetNodeOrNull<Label>(ScrapLabelPath);
        _healthLabel = GetNodeOrNull<Label>(HealthLabelPath);
        _fatigueLabel = GetNodeOrNull<Label>(FatigueLabelPath);
        _ammoLabel = GetNodeOrNull<Label>(AmmoLabelPath);
        _consumablesLabel = GetNodeOrNull<Label>(
            "Overlay/BottomRight_Corner/AmmoAndItemsPanel/ConsumablesValue");
        _mantisOverlay = GetNodeOrNull<ColorRect>(MantisOverlayPath);
        _mantisButton = GetNodeOrNull<Button>(
            "Overlay/BottomRight_Corner/AmmoAndItemsPanel/MantisButton");
        _armorPatchButton = GetNodeOrNull<Button>(
            "Overlay/BottomRight_Corner/AmmoAndItemsPanel/ArmorPatchButton");
        _healthBar = GetNodeOrNull<ProgressBar>(HealthBarPath);
        _fatigueBar = GetNodeOrNull<ProgressBar>(FatigueBarPath);
        _shelterPanel = GetNodeOrNull<ShelterManagementPanel>(ShelterPanelPath);

        if (_tensionLabel is null ||
            _pointsLabel is null ||
            _scrapLabel is null ||
            _healthLabel is null ||
            _fatigueLabel is null ||
            _ammoLabel is null ||
            _consumablesLabel is null ||
            _mantisOverlay is null ||
            _mantisButton is null ||
            _armorPatchButton is null ||
            _healthBar is null ||
            _fatigueBar is null ||
            _shelterPanel is null)
        {
            throw new InvalidOperationException(
                "HUDLayer requires valid status controls and a shelter management panel.");
        }

        VBoxContainer statusPanel = GetNode<VBoxContainer>(
            "Overlay/TopLeft_Corner/SquadStatusPanel");
        _booleanIndicatorLabel = new Label
        {
            Name = "BooleanIndicators",
            Text = string.Empty,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _booleanIndicatorLabel.AddThemeFontSizeOverride("font_size", 8);
        _booleanIndicatorLabel.AddThemeColorOverride(
            "font_color",
            new Color(0.35f, 0.95f, 0.82f));
        statusPanel.AddChild(_booleanIndicatorLabel);

        _comboWindowIndicatorLabel = new Label
        {
            Name = "ComboWindowIndicator",
            Text = string.Empty,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _comboWindowIndicatorLabel.AddThemeFontSizeOverride("font_size", 8);
        _comboWindowIndicatorLabel.AddThemeColorOverride(
            "font_color",
            new Color(0.35f, 0.95f, 0.82f));
        statusPanel.AddChild(_comboWindowIndicatorLabel);

        _lastHitTrophyIndicatorLabel = new Label
        {
            Name = "LastHitTrophyIndicator",
            Text = string.Empty,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _lastHitTrophyIndicatorLabel.AddThemeFontSizeOverride("font_size", 8);
        _lastHitTrophyIndicatorLabel.AddThemeColorOverride(
            "font_color",
            new Color(1.0f, 0.78f, 0.31f));
        statusPanel.AddChild(_lastHitTrophyIndicatorLabel);

        _shelterPanel.Closed += OnShelterClosed;
        GetNode<Button>("Overlay/BottomLeft_Corner/RoleSelectionButtons/LeaderButton").Pressed += OnLeaderSelected;
        GetNode<Button>("Overlay/BottomLeft_Corner/RoleSelectionButtons/RifleButton").Pressed += OnRifleSelected;
        GetNode<Button>("Overlay/BottomRight_Corner/AmmoAndItemsPanel/MedkitButton").Pressed += OnMedkitRequested;
        _armorPatchButton.Pressed += OnArmorPatchRequested;
        _mantisButton.Pressed += ToggleMantisVision;
        _orchestrator = GetNodeOrNull<Orchestrator>("/root/Orchestrator");
        if (_orchestrator is null)
        {
            throw new InvalidOperationException(
                "Orchestrator Autoload was not found at /root/Orchestrator.");
        }

        _orchestrator.CrisisTensionChanged += OnCrisisTensionChanged;
        _orchestrator.PointsChanged += OnPointsChanged;
        _orchestrator.PresentationStateWordChanged += OnPresentationStateWordChanged;

        OnCrisisTensionChanged(_orchestrator.CrisisTension);
        OnPointsChanged(_orchestrator.Points, _orchestrator.Scrap);
        OnPresentationStateWordChanged(_orchestrator.StateWord);
        if (GetTree().GetFirstNodeInGroup("Player") is PlayerController player)
            BindPlayer(player);

        _sceneTree = GetTree();
        _sceneTree.NodeAdded += OnSceneNodeAdded;
    }

    public override void _ExitTree()
    {
        if (_sceneTree is not null)
        {
            _sceneTree.NodeAdded -= OnSceneNodeAdded;
        }

        if (HasNode("Overlay/BottomLeft_Corner/RoleSelectionButtons/LeaderButton"))
        {
            GetNode<Button>("Overlay/BottomLeft_Corner/RoleSelectionButtons/LeaderButton").Pressed -= OnLeaderSelected;
        }

        if (HasNode("Overlay/BottomLeft_Corner/RoleSelectionButtons/RifleButton"))
        {
            GetNode<Button>("Overlay/BottomLeft_Corner/RoleSelectionButtons/RifleButton").Pressed -= OnRifleSelected;
        }

        if (HasNode("Overlay/BottomRight_Corner/AmmoAndItemsPanel/MedkitButton"))
        {
            GetNode<Button>("Overlay/BottomRight_Corner/AmmoAndItemsPanel/MedkitButton").Pressed -= OnMedkitRequested;
        }

        if (_armorPatchButton is not null && GodotObject.IsInstanceValid(_armorPatchButton))
        {
            _armorPatchButton.Pressed -= OnArmorPatchRequested;
        }

        if (_mantisButton is not null && GodotObject.IsInstanceValid(_mantisButton))
        {
            _mantisButton.Pressed -= ToggleMantisVision;
        }

        if (_shelterPanel is not null && GodotObject.IsInstanceValid(_shelterPanel))
        {
            _shelterPanel.Closed -= OnShelterClosed;
        }

        if (_hudPlayer is not null && GodotObject.IsInstanceValid(_hudPlayer))
        {
            _hudPlayer.DamageTaken -= OnPlayerDamageTaken;
        }

        if (_orchestrator is null || !GodotObject.IsInstanceValid(_orchestrator))
        {
            return;
        }

        _orchestrator.CrisisTensionChanged -= OnCrisisTensionChanged;
        _orchestrator.PointsChanged -= OnPointsChanged;
        _orchestrator.PresentationStateWordChanged -= OnPresentationStateWordChanged;
    }

    private void OnSceneNodeAdded(Node node)
    {
        if (node is PlayerController player)
        {
            Callable.From(() => BindPlayer(player)).CallDeferred();
        }
    }

    private void BindPlayer(PlayerController player)
    {
        if (_hudPlayer == player || !GodotObject.IsInstanceValid(player))
        {
            return;
        }

        _hudPlayer = player;
        SetConsumables(
            player.CurrentMedkits,
            player.CurrentArmorPatches,
            Mathf.CeilToInt(player.MedkitUseTimeRemaining),
            Mathf.CeilToInt(player.ArmorPatchTimeRemaining));
        SetPlayerHealth(player.Health, player.MaxHealth);
        WeaponController? weapon = player.CurrentWeapon;
        if (weapon is not null)
        {
            SetAmmo(weapon.CurrentAmmo, weapon.ReserveAmmo);
        }
        player.DamageTaken += OnPlayerDamageTaken;
    }

    public void SetSquadVitals(float healthPercent, float fatiguePercent)
    {
        float health = Mathf.Clamp(healthPercent, 0.0f, 100.0f);
        float fatigue = Mathf.Clamp(fatiguePercent, 0.0f, 100.0f);

        if (_healthBar is not null)
        {
            _healthBar.Value = health;
        }

        if (_fatigueBar is not null)
        {
            _fatigueBar.Value = fatigue;
        }

        if (_healthLabel is not null)
        {
            _healthLabel.Text = $"HEALTH  {health:0}%";
        }

        if (_fatigueLabel is not null)
        {
            _fatigueLabel.Text = $"FATIGUE  {fatigue:0}%";
        }
    }

    public void SetSquadHealth(float healthPercent)
    {
        float health = Mathf.Clamp(healthPercent, 0.0f, 100.0f);

        if (_healthBar is not null)
        {
            _healthBar.Value = health;
        }

        if (_healthLabel is not null)
        {
            _healthLabel.Text = $"HEALTH  {health:0}%";
        }
    }

    private void SetPlayerHealth(float hp, float maxHp)
    {
        if (!float.IsFinite(hp) || !float.IsFinite(maxHp) || maxHp <= 0.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(maxHp),
                "Player health and maximum health must be finite, with a positive maximum.");
        }

        SetSquadHealth(Mathf.Clamp(hp / maxHp, 0.0f, 1.0f) * 100.0f);
    }

    private void OnPlayerDamageTaken(float amount, float health)
    {
        if (_hudPlayer is not null)
        {
            SetPlayerHealth(health, _hudPlayer.MaxHealth);
        }
    }

    private void OnPresentationStateWordChanged(long stateWord)
    {
        byte flags = BooleanAtlasMasks.GetPlayerMetaFlags(unchecked((uint)stateWord));
        if (_hasBooleanIndicators && flags == _lastBooleanIndicators)
        {
            return;
        }

        _hasBooleanIndicators = true;
        _lastBooleanIndicators = flags;
        if (_booleanIndicatorLabel is null ||
            _comboWindowIndicatorLabel is null ||
            _lastHitTrophyIndicatorLabel is null)
        {
            return;
        }

        bool critical = (flags & BooleanAtlasMasks.HpCritLatch) != 0;
        bool surge = (flags & BooleanAtlasMasks.HpSurge30In10Seconds) != 0;
        bool comboWindow = (flags & BooleanAtlasMasks.ComboWindowExtended) != 0;
        bool lastHitTrophy = (flags & BooleanAtlasMasks.LastHitTrophy) != 0;

        _booleanIndicatorLabel.Text = critical
            ? "HP CRITICAL"
            : surge ? "HP SURGE" : string.Empty;
        _booleanIndicatorLabel.Visible = _booleanIndicatorLabel.Text.Length > 0;
        _booleanIndicatorLabel.AddThemeColorOverride(
            "font_color",
            critical
                ? new Color(1.0f, 0.34f, 0.31f)
                : new Color(0.35f, 0.95f, 0.82f));

        _comboWindowIndicatorLabel.Text = comboWindow ? "COMBO WINDOW EXTENDED" : string.Empty;
        _comboWindowIndicatorLabel.Visible = comboWindow;
        _lastHitTrophyIndicatorLabel.Text = lastHitTrophy ? "LAST HIT TROPHY" : string.Empty;
        _lastHitTrophyIndicatorLabel.Visible = lastHitTrophy;
    }

    public void SetAmmo(int currentAmmo, int reserveAmmo)
    {
        if (currentAmmo < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(currentAmmo));
        }

        if (reserveAmmo < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(reserveAmmo));
        }

        if (_ammoLabel is not null)
        {
            _ammoLabel.Text = $"AMMO  {currentAmmo}/{reserveAmmo}";
        }
    }

    public void SetConsumables(
        int medkits,
        int armorPatches,
        int medkitUseSeconds,
        int armorPatchSeconds)
    {
        if (medkits < 0 || armorPatches < 0 ||
            medkitUseSeconds < 0 || armorPatchSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(medkits));
        }

        if (_consumablesLabel is not null)
        {
            UserSettingsManager settings = UserSettingsManager.Instance;
            string medkitStatus = medkitUseSeconds > 0
                ? $"USING MEDKIT {medkitUseSeconds}s"
                : $"MEDKIT {medkits}/{PlayerController.MaxMedkits}  [{settings.GetKeyBinding("medkit")}]";
            string armorStatus = armorPatchSeconds > 0
                ? $"ARMOR {armorPatches}/{PlayerController.MaxArmorPatches}  {armorPatchSeconds}s"
                : $"ARMOR {armorPatches}/{PlayerController.MaxArmorPatches}  [{settings.GetKeyBinding("armor_patch")}]";
            _consumablesLabel.Text = $"{medkitStatus}\n{armorStatus}";
        }

        if (_armorPatchButton is not null)
        {
            Key armorPatchKey = UserSettingsManager.Instance.GetKeyBinding("armor_patch");
            _armorPatchButton.Text = $"ARMOR {armorPatches}/{PlayerController.MaxArmorPatches} [{armorPatchKey}]";
        }
    }

    public void ToggleMantisVision()
    {
        if (_mantisOverlay is null || _mantisButton is null)
        {
            GD.PushError("Mantis vision controls are not initialized.");
            return;
        }

        SetMantisVisionEnabled(!_mantisOverlay.Visible);
    }

    public void SetMantisVisionEnabled(bool enabled)
    {
        if (_mantisOverlay is null || _mantisButton is null)
        {
            GD.PushError("Mantis vision controls are not initialized.");
            return;
        }

        if (enabled && _mantisOverlay.Material is null && !TryLoadMantisShader())
        {
            _mantisOverlay.Visible = false;
            _mantisButton.Text = "MANTIS";
            return;
        }

        _mantisOverlay.Visible = enabled;
        _mantisButton.Text = enabled ? "MANTIS ON" : "MANTIS";
        EmitSignal(SignalName.MantisRequested, enabled);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!@event.IsActionPressed("shelter_menu") ||
            @event is InputEventKey { Echo: true } ||
            _shelterPanel is null)
        {
            return;
        }

        if (_shelterPanel.Visible)
        {
            _shelterPanel.Close();
            return;
        }

        _restoreCapturedMouse = Input.MouseMode == Input.MouseModeEnum.Captured;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _shelterPanel.Open();
        GetViewport().SetInputAsHandled();
    }

    private void OnShelterClosed()
    {
        if (_restoreCapturedMouse)
        {
            Input.MouseMode = Input.MouseModeEnum.Captured;
        }

        _restoreCapturedMouse = false;
    }

    private void OnCrisisTensionChanged(float value)
    {
        if (_tensionLabel is not null)
        {
            _tensionLabel.Text = $"TENSION  {value:P0}";
        }
    }

    private void OnPointsChanged(int points, int scrap)
    {
        if (_pointsLabel is not null)
        {
            _pointsLabel.Text = $"POINTS   {points}";
        }

        if (_scrapLabel is not null)
        {
            _scrapLabel.Text = $"SCRAP    {scrap}";
        }
    }

    private void OnLeaderSelected()
    {
        EmitSignal(SignalName.RoleSelected, "Leader");
    }

    private void OnRifleSelected()
    {
        EmitSignal(SignalName.RoleSelected, "Rifle");
    }

    private void OnMedkitRequested()
    {
        EmitSignal(SignalName.ItemUseRequested, "medkit");
        if (GetTree().GetFirstNodeInGroup("Player") is PlayerController player)
            player.UseMedkit();
    }

    private void OnArmorPatchRequested()
    {
        EmitSignal(SignalName.ItemUseRequested, "armor_patch");
        if (GetTree().GetFirstNodeInGroup("Player") is PlayerController player)
            player.UseArmorPatch();
    }

    private bool TryLoadMantisShader()
    {
        if (_mantisShaderLoadAttempted)
        {
            return false;
        }

        _mantisShaderLoadAttempted = true;
        Shader? shader = GD.Load<Shader>(MantisShaderPath);
        if (shader is null)
        {
            GD.PushWarning(
                $"Mantis vision shader '{MantisShaderPath}' could not be loaded; keeping the effect disabled.");
            return false;
        }

        _mantisOverlay!.Material = new ShaderMaterial { Shader = shader };
        return true;
    }
}
