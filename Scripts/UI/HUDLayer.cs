using System;
using ConquerOfDarkness.Contracts;
using ConquerOfDarkness.Core;
using Convergence.Modes.Horde;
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
    private Label? _aegisSlotLabel;
    private Label? _aegisSyncLabel;
    private Label? _eventBannerLabel;
    private Label? _comboChannelLabel;
    private Label? _flowChannelLabel;
    private Label? _debugTelemetryLabel;
    private ColorRect? _attackTelegraphFlash;
    private ColorRect? _eventBannerBackplate;
    private ColorRect? _flowIndicator;
    private Label? _ammoLabel;
    private Label? _consumablesLabel;
    private ColorRect? _mantisOverlay;
    private Button? _mantisButton;
    private Button? _armorPatchButton;
    private bool _mantisShaderLoadAttempted;
    private ProgressBar? _healthBar;
    private ProgressBar? _fatigueBar;
    private ProgressBar? _aegisSyncProgress;
    private ProgressBar? _comboWindowProgress;
    private Orchestrator? _orchestrator;
    private EventBus? _eventBus;
    private ShelterManagementPanel? _shelterPanel;
    private HordeLootAndScoringSystem? _hudScoringSystem;
    private bool _restoreCapturedMouse;
    private PlayerController? _hudPlayer;
    private CombatFeedbackController? _hudCombatFeedback;
    private SceneTree? _sceneTree;
    private readonly LayeredRigPiece?[] _layeredRigPieces = new LayeredRigPiece?[3];
    private byte _lastBooleanIndicators;
    private bool _hasBooleanIndicators;
    private bool _aegisWasPerfectWindow;
    private bool _debugTelemetryEnabled;
    private bool _eventBannerHighPriority;
    private bool _rigParryActive;
    private bool _rigHitstopActive;
    private bool _rigIsFase2;
    private string _lastBossCountdownId = string.Empty;
    private long _lastBossCountdownTargetUnixSeconds;
    private float _eventBannerRemaining;
    private float _attackTelegraphRemaining;
    private float _comboWindowRemaining;
    private Timer? _debugTelemetryTimer;
    private Timer? _rigReactionTimer;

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

        _aegisSlotLabel = new Label
        {
            Name = "AegisActiveSlot",
            Text = "AEGIS // PILOTO",
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _aegisSlotLabel.AddThemeFontSizeOverride("font_size", 8);
        _aegisSlotLabel.AddThemeColorOverride(
            "font_color",
            new Color(0.35f, 0.95f, 0.82f));
        statusPanel.AddChild(_aegisSlotLabel);

        _aegisSyncLabel = new Label
        {
            Name = "AegisSyncTimingLabel",
            Text = "SYNC // TAP T IN THE RING",
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        _aegisSyncLabel.AddThemeFontSizeOverride("font_size", 8);
        _aegisSyncLabel.AddThemeColorOverride(
            "font_color",
            new Color(1.0f, 0.78f, 0.31f));
        statusPanel.AddChild(_aegisSyncLabel);

        _aegisSyncProgress = new ProgressBar
        {
            Name = "AegisSyncTimingRing",
            MinValue = 0.0,
            MaxValue = 100.0,
            Value = 0.0,
            ShowPercentage = false,
            Visible = false,
            CustomMinimumSize = new Vector2(120.0f, 7.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        statusPanel.AddChild(_aegisSyncProgress);

        _eventBus = EventBus.Instance;
        _eventBus.OnBossCountdownDue += OnBossCountdownDue;
        BuildPresentationChannels();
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
            Callable.From(() => BindPlayer(player)).CallDeferred();
        if (GetTree().GetFirstNodeInGroup(HordeLootAndScoringSystem.HordeGroupName)
            is HordeLootAndScoringSystem scoringSystem)
        {
            BindScoringSystem(scoringSystem);
        }

        _sceneTree = GetTree();
        _sceneTree.NodeAdded += OnSceneNodeAdded;
        UpdatePresentationProcessState();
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

        if (_eventBus is not null && GodotObject.IsInstanceValid(_eventBus))
            _eventBus.OnBossCountdownDue -= OnBossCountdownDue;

        if (_rigReactionTimer is not null &&
            GodotObject.IsInstanceValid(_rigReactionTimer))
        {
            _rigReactionTimer.Timeout -= OnRigReactionTimeout;
            _rigReactionTimer.Stop();
        }

        if (_shelterPanel is not null && GodotObject.IsInstanceValid(_shelterPanel))
        {
            _shelterPanel.Closed -= OnShelterClosed;
        }

        if (_hudPlayer is not null && GodotObject.IsInstanceValid(_hudPlayer))
        {
            _hudPlayer.DamageTaken -= OnPlayerDamageTaken;
            _hudPlayer.AegisSlotChanged -= OnAegisSlotChanged;
            _hudPlayer.AegisSyncWindowChanged -= OnAegisSyncWindowChanged;
            _hudPlayer.ParrySucceeded -= OnPlayerParrySucceeded;
            _hudPlayer.AttackTelegraphStarted -= OnAttackTelegraphStarted;
        }
        if (_hudCombatFeedback is not null &&
            GodotObject.IsInstanceValid(_hudCombatFeedback))
        {
            _hudCombatFeedback.MicroHitstopRequested -= OnMicroHitstopRequested;
        }
        if (_hudScoringSystem is not null &&
            GodotObject.IsInstanceValid(_hudScoringSystem))
        {
            _hudScoringSystem.ComboChanged -= OnComboChanged;
            _hudScoringSystem.LootCollected -= OnLootCollected;
        }
        if (_debugTelemetryTimer is not null &&
            GodotObject.IsInstanceValid(_debugTelemetryTimer))
        {
            _debugTelemetryTimer.Timeout -= OnDebugTelemetryTimeout;
            _debugTelemetryTimer.Stop();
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
        else if (node is HordeLootAndScoringSystem scoringSystem)
        {
            Callable.From(() => BindScoringSystem(scoringSystem)).CallDeferred();
        }
    }

    private void BindPlayer(PlayerController player)
    {
        if (_hudPlayer == player || !GodotObject.IsInstanceValid(player))
        {
            return;
        }

        if (_hudPlayer is not null && GodotObject.IsInstanceValid(_hudPlayer))
        {
            _hudPlayer.DamageTaken -= OnPlayerDamageTaken;
            _hudPlayer.AegisSlotChanged -= OnAegisSlotChanged;
            _hudPlayer.AegisSyncWindowChanged -= OnAegisSyncWindowChanged;
            _hudPlayer.ParrySucceeded -= OnPlayerParrySucceeded;
            _hudPlayer.AttackTelegraphStarted -= OnAttackTelegraphStarted;
        }
        if (_hudCombatFeedback is not null &&
            GodotObject.IsInstanceValid(_hudCombatFeedback))
        {
            _hudCombatFeedback.MicroHitstopRequested -= OnMicroHitstopRequested;
        }

        _hudPlayer = player;
        _hudCombatFeedback = player.GetNodeOrNull<CombatFeedbackController>(
            "CombatFeedbackController")
            ?? throw new InvalidOperationException(
                "PlayerController must provide its CombatFeedbackController before HUD binding.");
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
        player.AegisSlotChanged += OnAegisSlotChanged;
        player.AegisSyncWindowChanged += OnAegisSyncWindowChanged;
        player.ParrySucceeded += OnPlayerParrySucceeded;
        player.AttackTelegraphStarted += OnAttackTelegraphStarted;
        _hudCombatFeedback.MicroHitstopRequested += OnMicroHitstopRequested;
        player.PublishAegisHudState();
    }

    private void BindScoringSystem(HordeLootAndScoringSystem scoringSystem)
    {
        if (_hudScoringSystem == scoringSystem ||
            !GodotObject.IsInstanceValid(scoringSystem))
        {
            return;
        }

        if (_hudScoringSystem is not null &&
            GodotObject.IsInstanceValid(_hudScoringSystem))
        {
            _hudScoringSystem.ComboChanged -= OnComboChanged;
            _hudScoringSystem.LootCollected -= OnLootCollected;
        }

        _hudScoringSystem = scoringSystem;
        scoringSystem.ComboChanged += OnComboChanged;
        scoringSystem.LootCollected += OnLootCollected;
        OnComboChanged(scoringSystem.KillStreak, scoringSystem.ComboMultiplier);
    }

    public override void _Process(double delta)
    {
        bool shouldProcess = false;
        PlayerController? player = _hudPlayer;
        ProgressBar? ring = _aegisSyncProgress;
        if (player is not null &&
            ring is not null &&
            GodotObject.IsInstanceValid(player) &&
            ring.Visible)
        {
            ring.Value = player.AegisSyncWindowProgress * 100.0f;
            bool perfectWindow = player.IsAegisSyncPerfectWindow;
            if (_aegisWasPerfectWindow != perfectWindow)
            {
                _aegisWasPerfectWindow = perfectWindow;
                ring.Modulate = perfectWindow
                    ? new Color(0.35f, 1.0f, 0.65f)
                    : new Color(1.0f, 0.78f, 0.31f);
                if (_aegisSyncLabel is not null)
                    _aegisSyncLabel.Text = perfectWindow
                        ? "SYNC // HIT NOW"
                        : "SYNC // TAP T IN THE RING";
            }

            shouldProcess = true;
        }

        if (_eventBannerRemaining > 0.0f)
        {
            _eventBannerRemaining = Mathf.Max(0.0f, _eventBannerRemaining - (float)delta);
            if (_eventBannerRemaining == 0.0f &&
                _eventBannerBackplate is not null &&
                _eventBannerLabel is not null)
            {
                _eventBannerBackplate.Visible = false;
                _eventBannerLabel.Visible = false;
                _eventBannerHighPriority = false;
            }
            else
                shouldProcess = true;
        }

        if (_comboWindowRemaining > 0.0f && _comboWindowProgress is not null)
        {
            _comboWindowRemaining = Mathf.Max(0.0f, _comboWindowRemaining - (float)delta);
            _comboWindowProgress.Value = _comboWindowRemaining /
                GetComboDecayDuration() * 100.0f;
            if (_comboWindowRemaining == 0.0f)
            {
                _comboWindowProgress.Visible = false;
                if (_comboChannelLabel is not null)
                    _comboChannelLabel.Visible = false;
            }
            else
            {
                shouldProcess = true;
            }
        }

        if (_attackTelegraphRemaining > 0.0f && _attackTelegraphFlash is not null)
        {
            _attackTelegraphRemaining = Mathf.Max(
                0.0f,
                _attackTelegraphRemaining - (float)delta);
            if (_attackTelegraphRemaining > 0.0f)
            {
                float phase = _attackTelegraphRemaining % 0.12f;
                float alpha = phase < 0.06f ? 0.24f : 0.08f;
                _attackTelegraphFlash.Color = new Color(0.92f, 0.08f, 0.04f, alpha);
                shouldProcess = true;
            }
            else
            {
                _attackTelegraphFlash.Visible = false;
            }
        }

        if (!shouldProcess)
            SetProcess(false);
    }

    private void OnAttackTelegraphStarted()
    {
        if (_attackTelegraphFlash is null)
            return;

        _attackTelegraphRemaining = EnemyController.AttackTelegraphDurationSeconds;
        _attackTelegraphFlash.Visible = true;
        UpdatePresentationProcessState();
    }

    private void OnAegisSlotChanged(int slotIndex, string slotLabel, bool companionTarget)
    {
        if (_aegisSlotLabel is null)
            return;

        string slotText = slotIndex >= 0
            ? $"SLOT {slotIndex + 1} {slotLabel}"
            : slotLabel;
        _aegisSlotLabel.Text = companionTarget
            ? $"AEGIS {slotText} // COMPANERO"
            : $"AEGIS {slotText}";
    }

    private void OnAegisSyncWindowChanged(bool active)
    {
        if (_aegisSyncProgress is null || _aegisSyncLabel is null)
            return;

        _aegisSyncProgress.Visible = active;
        _aegisSyncLabel.Visible = active;
        _aegisSyncProgress.Value = 0.0;
        _aegisWasPerfectWindow = false;
        if (active)
        {
            _aegisSyncProgress.Modulate = new Color(1.0f, 0.78f, 0.31f);
            _aegisSyncLabel.Text = "SYNC // TAP T IN THE RING";
        }
        UpdatePresentationProcessState();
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

        byte previousFlags = _lastBooleanIndicators;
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

        bool isFase2 = (flags & BooleanAtlasMasks.IsFase2) != 0;
        _rigIsFase2 = isFase2;
        _flowIndicator!.Color = isFase2
            ? new Color(0.76f, 0.96f, 1.0f)
            : surge
                ? new Color(1.0f, 0.55f, 0.19f)
                : new Color(0.24f, 0.65f, 0.68f);
        _flowChannelLabel!.Text = isFase2
            ? "FLOW // OVERDRIVE"
            : surge ? "FLOW // SURGE" : "FLOW // STANDBY";
        ApplyLayeredRigReaction(Vector2.Zero);

        if (lastHitTrophy &&
            (previousFlags & BooleanAtlasMasks.LastHitTrophy) == 0)
        {
            ShowEventBanner("LAST HIT", highPriority: true);
        }
    }

    private void OnBossCountdownDue(string bossId, long targetUnixSeconds)
    {
        if (bossId == _lastBossCountdownId &&
            targetUnixSeconds == _lastBossCountdownTargetUnixSeconds)
        {
            return;
        }

        _lastBossCountdownId = bossId;
        _lastBossCountdownTargetUnixSeconds = targetUnixSeconds;
        ShowEventBanner("BOSS EN 5 MIN", highPriority: true, durationSeconds: 4.0f);
    }

    private void OnPlayerParrySucceeded()
    {
        _rigParryActive = true;
        _rigReactionTimer?.Start(0.18);
        ApplyLayeredRigReaction(new Vector2(0.0f, -2.5f));
    }

    private void OnMicroHitstopRequested(float durationSeconds)
    {
        _rigHitstopActive = true;
        _rigReactionTimer?.Start(Mathf.Clamp(durationSeconds + 0.06f, 0.07f, 0.14f));
        float impulse = Mathf.Clamp(durationSeconds * 40.0f, 1.0f, 3.2f);
        ApplyLayeredRigReaction(new Vector2(-impulse, 0.0f));
    }

    private void OnRigReactionTimeout()
    {
        _rigParryActive = false;
        _rigHitstopActive = false;
        ApplyLayeredRigReaction(Vector2.Zero);
    }

    private void ApplyLayeredRigReaction(Vector2 impulse)
    {
        for (int index = 0; index < _layeredRigPieces.Length; index++)
        {
            _layeredRigPieces[index]?.SetCombatReaction(
                _rigParryActive,
                _rigHitstopActive,
                _rigIsFase2,
                impulse);
        }
    }

    public void ShowEventBanner(
        string text,
        bool highPriority,
        float durationSeconds = 2.5f)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (!float.IsFinite(durationSeconds) || durationSeconds <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(durationSeconds));
        if (_eventBannerRemaining > 0.0f &&
            _eventBannerHighPriority &&
            !highPriority)
        {
            return;
        }
        if (_eventBannerLabel is null || _eventBannerBackplate is null)
            throw new InvalidOperationException("HUD presentation channels are not initialized.");

        _eventBannerHighPriority = highPriority;
        _eventBannerLabel.Text = text;
        _eventBannerLabel.Visible = true;
        _eventBannerBackplate.Color = highPriority
            ? new Color(0.44f, 0.13f, 0.10f, 0.9f)
            : new Color(0.08f, 0.31f, 0.36f, 0.88f);
        _eventBannerLabel.AddThemeColorOverride(
            "font_color",
            highPriority
                ? new Color(1.0f, 0.78f, 0.43f)
                : new Color(0.61f, 0.94f, 1.0f));
        _eventBannerBackplate.Visible = true;
        _eventBannerRemaining = durationSeconds;
        UpdatePresentationProcessState();
    }

    private void OnComboChanged(int killStreak, float multiplier)
    {
        if (_comboChannelLabel is null || _comboWindowProgress is null)
            return;

        if (killStreak <= 0)
        {
            _comboWindowRemaining = 0.0f;
            _comboChannelLabel.Visible = false;
            _comboWindowProgress.Visible = false;
            UpdatePresentationProcessState();
            return;
        }

        string rank = killStreak >= 50 ? "S"
            : killStreak >= 35 ? "A"
            : killStreak >= 20 ? "B"
            : killStreak >= 10 ? "C"
            : killStreak >= 5 ? "D+" : "D";
        _comboChannelLabel.Text = $"COMBO {killStreak:D2} // RANK {rank} // x{multiplier:0.0}";
        _comboChannelLabel.Visible = true;
        _comboWindowProgress.Visible = true;
        _comboWindowRemaining = GetComboDecayDuration();
        _comboWindowProgress.Value = 100.0;
        UpdatePresentationProcessState();
    }

    private void OnLootCollected(int rarity, int pointsAwarded)
    {
        _ = pointsAwarded;
        if (rarity == (int)LootRarity.Epic)
            ShowEventBanner("ITEM ÉPICO", highPriority: true);
        else if (rarity == (int)LootRarity.Legendary)
            ShowEventBanner("ITEM LEGENDARY", highPriority: true);
    }

    private void BuildPresentationChannels()
    {
        Texture2D rigAtlas = GD.Load<Texture2D>(
            "res://Assets/Tiles/texture_08_128x128.png")
            ?? throw new InvalidOperationException("The shared HUD rig atlas could not be loaded.");
        BuildLayeredRigOverlay(rigAtlas);

        var channelRoot = new Control
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        AddChild(channelRoot);

        _attackTelegraphFlash = new ColorRect
        {
            Name = "AttackTelegraphFlash",
            Visible = false,
            Color = new Color(0.92f, 0.08f, 0.04f, 0.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f
        };
        channelRoot.AddChild(_attackTelegraphFlash);

        _eventBannerBackplate = new ColorRect
        {
            Name = "EventBannerBackplate",
            Visible = false,
            Color = new Color(0.44f, 0.13f, 0.10f, 0.9f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            OffsetLeft = -220.0f,
            OffsetTop = 42.0f,
            OffsetRight = 220.0f,
            OffsetBottom = 82.0f
        };
        channelRoot.AddChild(_eventBannerBackplate);
        _eventBannerLabel = new Label
        {
            Name = "EventBanner",
            Visible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            OffsetLeft = -210.0f,
            OffsetTop = 42.0f,
            OffsetRight = 210.0f,
            OffsetBottom = 82.0f
        };
        _eventBannerLabel.AddThemeFontSizeOverride("font_size", 18);
        channelRoot.AddChild(_eventBannerLabel);

        _comboChannelLabel = new Label
        {
            Name = "ComboChannel",
            Visible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            OffsetLeft = -300.0f,
            OffsetTop = 0.42f * GetViewport().GetVisibleRect().Size.Y,
            OffsetRight = -28.0f,
            OffsetBottom = 0.42f * GetViewport().GetVisibleRect().Size.Y + 28.0f
        };
        _comboChannelLabel.AddThemeFontSizeOverride("font_size", 16);
        _comboChannelLabel.AddThemeColorOverride("font_color", new Color(1.0f, 0.78f, 0.43f));
        channelRoot.AddChild(_comboChannelLabel);
        _comboWindowProgress = new ProgressBar
        {
            Name = "ComboWindowRing",
            MinValue = 0.0,
            MaxValue = 100.0,
            Value = 0.0,
            ShowPercentage = false,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            OffsetLeft = -260.0f,
            OffsetTop = 0.42f * GetViewport().GetVisibleRect().Size.Y + 30.0f,
            OffsetRight = -28.0f,
            OffsetBottom = 0.42f * GetViewport().GetVisibleRect().Size.Y + 36.0f
        };
        channelRoot.AddChild(_comboWindowProgress);

        _flowIndicator = new ColorRect
        {
            Name = "FlowIndicator",
            Color = new Color(0.24f, 0.65f, 0.68f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            OffsetLeft = -14.0f,
            OffsetTop = 0.5f * GetViewport().GetVisibleRect().Size.Y - 36.0f,
            OffsetRight = -6.0f,
            OffsetBottom = 0.5f * GetViewport().GetVisibleRect().Size.Y + 36.0f
        };
        channelRoot.AddChild(_flowIndicator);
        _flowChannelLabel = new Label
        {
            Name = "FlowChannel",
            Text = "FLOW // STANDBY",
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            OffsetLeft = -176.0f,
            OffsetTop = 0.5f * GetViewport().GetVisibleRect().Size.Y - 14.0f,
            OffsetRight = -24.0f,
            OffsetBottom = 0.5f * GetViewport().GetVisibleRect().Size.Y + 14.0f
        };
        _flowChannelLabel.AddThemeFontSizeOverride("font_size", 10);
        _flowChannelLabel.AddThemeColorOverride("font_color", new Color(0.61f, 0.94f, 1.0f));
        channelRoot.AddChild(_flowChannelLabel);

        _debugTelemetryLabel = new Label
        {
            Name = "DebugTelemetry",
            Text = string.Empty,
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = 14.0f,
            OffsetTop = -52.0f,
            OffsetRight = 360.0f,
            OffsetBottom = -14.0f
        };
        _debugTelemetryLabel.AddThemeFontSizeOverride("font_size", 10);
        _debugTelemetryLabel.AddThemeColorOverride("font_color", new Color(0.58f, 0.9f, 1.0f));
        channelRoot.AddChild(_debugTelemetryLabel);
        _debugTelemetryTimer = new Timer
        {
            WaitTime = 0.25,
            OneShot = false,
            Autostart = false
        };
        _debugTelemetryTimer.Timeout += OnDebugTelemetryTimeout;
        AddChild(_debugTelemetryTimer);
    }

    private void BuildLayeredRigOverlay(Texture2D atlas)
    {
        Vector2 viewportSize = GetViewport().GetVisibleRect().Size;
        Vector2 center = new(viewportSize.X - 202.0f, viewportSize.Y * 0.5f);
        Rect2 region = new(Vector2.Zero, atlas.GetSize());
        Vector2 pivot = atlas.GetSize() * 0.5f;

        _layeredRigPieces[0] = CreateLayeredRigPiece(
            "AegisRigBaseLayer",
            atlas,
            region,
            pivot,
            center + new Vector2(0.0f, -16.0f),
            new Vector2(0.24f, 0.045f),
            3,
            0.65f,
            new Color(0.16f, 0.48f, 0.52f, 0.8f));
        _layeredRigPieces[1] = CreateLayeredRigPiece(
            "AegisRigTorsoLayer",
            atlas,
            region,
            pivot,
            center,
            new Vector2(0.28f, 0.045f),
            4,
            1.0f,
            new Color(0.22f, 0.65f, 0.67f, 0.9f));
        _layeredRigPieces[2] = CreateLayeredRigPiece(
            "AegisVisorOverlay",
            atlas,
            region,
            pivot,
            center + new Vector2(0.0f, 16.0f),
            new Vector2(0.18f, 0.045f),
            5,
            1.4f,
            new Color(0.52f, 0.88f, 0.9f, 0.95f));

        _rigReactionTimer = new Timer
        {
            Name = "LayeredRigReactionTimer",
            OneShot = true
        };
        _rigReactionTimer.Timeout += OnRigReactionTimeout;
        AddChild(_rigReactionTimer);
    }

    private LayeredRigPiece CreateLayeredRigPiece(
        string pieceName,
        Texture2D atlas,
        Rect2 region,
        Vector2 pivot,
        Vector2 position,
        Vector2 scale,
        int zIndex,
        float parallaxFactor,
        Color modulate)
    {
        var piece = new LayeredRigPiece
        {
            Name = pieceName,
            Atlas = atlas,
            AtlasRegion = region,
            Pivot = pivot,
            LayerZIndex = zIndex,
            ParallaxFactor = parallaxFactor,
            Position = position,
            Scale = scale,
            Modulate = modulate
        };
        AddChild(piece);
        return piece;
    }

    private float GetComboDecayDuration() =>
        _hudScoringSystem is { ComboDecayTime: > 0.0f } scoringSystem
            ? scoringSystem.ComboDecayTime
            : 3.0f;

    private void UpdatePresentationProcessState() =>
        SetProcess(
            _eventBannerRemaining > 0.0f ||
            _attackTelegraphRemaining > 0.0f ||
            _comboWindowRemaining > 0.0f ||
            _debugTelemetryEnabled ||
            (_aegisSyncProgress?.Visible ?? false));

    private void OnDebugTelemetryTimeout()
    {
        if (_debugTelemetryEnabled && _debugTelemetryLabel is not null)
        {
            _debugTelemetryLabel.Text =
                $"DEBUG // FPS {Engine.GetFramesPerSecond()} // COMBO {_hudScoringSystem?.KillStreak ?? 0}";
        }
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
        if (@event is InputEventKey
            {
                Pressed: true,
                Echo: false,
                Keycode: Key.F3
            })
        {
            _debugTelemetryEnabled = false;
            if (_debugTelemetryLabel is not null)
            {
                _debugTelemetryLabel.Visible = false;
                _debugTelemetryTimer?.Stop();
            }
            UpdatePresentationProcessState();
            GetViewport().SetInputAsHandled();
            return;
        }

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
