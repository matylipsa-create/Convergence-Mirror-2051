using System;
using System.Collections.Generic;
using System.Linq;
using ConquerOfDarkness.Data;
using ConquerOfDarkness.Equipment;
using Convergence.Binders;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.UI;

public partial class AegisHangarPanel : Control
{
    private static readonly string[] AegisColors =
    {
        "metal",
        "gray",
        "flesh",
        "steel_blue",
        "abyssal_red",
        "golden_accent",
        "tech_cyan",
        "ink",
        "base"
    };

    private PlayerProgressStore _progressStore = null!;
    private AegisCustomizationManager _customization = null!;
    private AegisCoreSystem _coreSystem = null!;
    private SaveManager _saveManager = null!;
    private AegisAssemblyBinder _previewBinder = null!;
    private OptionButton _archetypeSelector = null!;
    private OptionButton _colorSelector = null!;
    private Label _detailsLabel = null!;
    private Label _saveStatus = null!;
    private VBoxContainer _loadoutRows = null!;
    private bool _refreshing;

    [Signal]
    public delegate void ClosedEventHandler();

    public override void _Ready()
    {
        _progressStore = GetNodeOrNull<PlayerProgressStore>("/root/PlayerProgressStore")
            ?? throw new InvalidOperationException("The AEGIS hangar requires the PlayerProgressStore autoload.");
        _customization = new AegisCustomizationManager { Name = "AegisCustomizationManager" };
        AddChild(_customization);
        _coreSystem = new AegisCoreSystem { Name = "AegisCoreSystem" };
        AddChild(_coreSystem);
        _saveManager = GetNodeOrNull<SaveManager>("/root/SaveManager")
            ?? throw new InvalidOperationException("The AEGIS hangar requires the SaveManager autoload.");

        _customization.LoadProgress(_progressStore.CurrentProgress);
        _coreSystem.LoadProgress(_progressStore.CurrentProgress);
        EnsureDefaultLoadout();
        BuildInterface();
        RefreshControls();
    }

    private void BuildInterface()
    {
        SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var backdrop = new ColorRect
        {
            Color = new Color(0.008f, 0.018f, 0.03f, 0.88f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);

        var panel = new PanelContainer
        {
            CustomMinimumSize = new Vector2(920.0f, 620.0f),
            AnchorLeft = 0.5f,
            AnchorTop = 0.5f,
            AnchorRight = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -460.0f,
            OffsetTop = -310.0f,
            OffsetRight = 460.0f,
            OffsetBottom = 310.0f
        };
        AddChild(panel);

        var outer = new VBoxContainer();
        outer.AddThemeConstantOverride("separation", 12);
        panel.AddChild(outer);
        var header = new HBoxContainer();
        outer.AddChild(header);
        var title = new Label
        {
            Text = "SS ALLUVION  //  A.E.G.I.S. HANGAR",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center
        };
        title.AddThemeFontSizeOverride("font_size", 22);
        title.AddThemeColorOverride("font_color", new Color(0.32f, 0.88f, 0.92f));
        header.AddChild(title);
        var closeButton = new Button { Text = "CLOSE" };
        closeButton.Pressed += Close;
        header.AddChild(closeButton);

        var body = new HBoxContainer();
        body.AddThemeConstantOverride("separation", 18);
        body.SizeFlagsVertical = SizeFlags.ExpandFill;
        outer.AddChild(body);

        var previewColumn = new VBoxContainer
        {
            CustomMinimumSize = new Vector2(390.0f, 0.0f),
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        body.AddChild(previewColumn);
        var viewportContainer = new SubViewportContainer
        {
            CustomMinimumSize = new Vector2(390.0f, 455.0f),
            SizeFlagsVertical = SizeFlags.ExpandFill,
            Stretch = true
        };
        previewColumn.AddChild(viewportContainer);
        var viewport = new SubViewport
        {
            Name = "AegisPreviewViewport",
            Size = new Vector2I(520, 600),
            OwnWorld3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always
        };
        viewportContainer.AddChild(viewport);
        BuildPreviewWorld(viewport);

        _detailsLabel = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(390.0f, 74.0f)
        };
        previewColumn.AddChild(_detailsLabel);

        var optionsScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(470.0f, 0.0f),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        body.AddChild(optionsScroll);
        var options = new VBoxContainer();
        options.AddThemeConstantOverride("separation", 8);
        options.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        optionsScroll.AddChild(options);

        options.AddChild(new Label { Text = "CHASSIS / ARCHETYPE" });
        _archetypeSelector = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (AegisSetDefinition set in AegisCustomizationManager.AllSets.OrderBy(set => set.Archetype))
            _archetypeSelector.AddItem(set.DisplayName, (int)set.Archetype);
        _archetypeSelector.ItemSelected += OnArchetypeSelected;
        options.AddChild(_archetypeSelector);

        options.AddChild(new Label { Text = "PAINT FINISH" });
        _colorSelector = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (string color in AegisColors)
            _colorSelector.AddItem(color.Replace('_', ' ').ToUpperInvariant());
        _colorSelector.ItemSelected += OnColorSelected;
        options.AddChild(_colorSelector);

        options.AddChild(new Label { Text = "EQUIPPED PIECES  //  SELECT A SLOT TO MIX CHASSIS PARTS" });
        _loadoutRows = new VBoxContainer();
        _loadoutRows.AddThemeConstantOverride("separation", 5);
        options.AddChild(_loadoutRows);
        _saveStatus = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            Text = "Loadout saves to user://player_progress.json."
        };
        options.AddChild(_saveStatus);
    }

    private void BuildPreviewWorld(SubViewport viewport)
    {
        var stage = new Node3D { Name = "PreviewStage" };
        viewport.AddChild(stage);
        stage.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.025f, 0.045f, 0.07f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.58f, 0.67f, 0.78f),
                AmbientLightEnergy = 0.8f
            }
        });
        stage.AddChild(new DirectionalLight3D
        {
            Rotation = new Vector3(-0.72f, -0.55f, 0.0f),
            LightEnergy = 1.35f,
            ShadowEnabled = false
        });
        stage.AddChild(new MeshInstance3D
        {
            Position = new Vector3(0.0f, -0.08f, 0.0f),
            Mesh = new PlaneMesh { Size = new Vector2(8.0f, 8.0f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.045f, 0.075f, 0.1f),
                Roughness = 1.0f
            }
        });
        _previewBinder = new AegisAssemblyBinder
        {
            Name = "HangarAegisPreview",
            Scale = new Vector3(0.9f, 0.9f, 0.9f)
        };
        stage.AddChild(_previewBinder);

        var camera = new Camera3D
        {
            Position = new Vector3(0.0f, 1.35f, 5.4f),
            Current = true,
            Fov = 42.0f
        };
        stage.AddChild(camera);
        camera.LookAt(new Vector3(0.0f, 0.88f, 0.0f));
    }

    private void RefreshControls()
    {
        _refreshing = true;
        AegisSetDefinition selectedSet = AegisCustomizationManager.GetSet(_customization.CurrentArchetype);
        int archetypeIndex = _archetypeSelector.GetItemIndex((int)_customization.CurrentArchetype);
        _archetypeSelector.Select(archetypeIndex);
        int colorIndex = Array.IndexOf(AegisColors, _saveManager.CurrentData.AegisColor);
        _colorSelector.Select(colorIndex >= 0 ? colorIndex : 0);

        CoreProfileDefinition core = AegisCoreSystem.GetProfile(selectedSet.CoreProfile);
        AegisLoadoutStats stats = AegisCustomizationManager.CalculateLoadoutStats(
            _customization.EquippedPieces,
            _customization.CurrentArchetype);
        _detailsLabel.Text =
            $"{selectedSet.DisplayName}  //  {selectedSet.Advantage}\n" +
            $"TRADE-OFF: {selectedSet.Tradeoff}\n" +
            $"CORE: {core.Profile}  |  DMG {core.DamageMultiplier:P0}  " +
            $"DEF {core.DefenseMultiplier:P0}  MOB {core.MobilityMultiplier:P0}\n" +
            $"LOADOUT: {stats.TotalMassKg:0} kg  |  Mobility {stats.MobilityMultiplier:P0}  " +
            $"Durability {stats.DurabilityMultiplier:P0}  Armor {stats.ArmorRating:0}\n" +
            $"WEAPON: {stats.WeaponDamageMultiplier:P0} damage  |  {stats.WeaponCooldownSeconds:0.00}s cycle";

        foreach (Node child in _loadoutRows.GetChildren())
        {
            _loadoutRows.RemoveChild(child);
            child.QueueFree();
        }
        HashSet<string> unlockedPieces = new(_customization.UnlockedPieces, StringComparer.Ordinal);
        foreach (AegisCustomizationSlot slot in Enum.GetValues<AegisCustomizationSlot>())
        {
            var row = new HBoxContainer();
            row.AddChild(new Label
            {
                Text = slot.ToString().ToUpperInvariant(),
                CustomMinimumSize = new Vector2(95.0f, 0.0f),
                VerticalAlignment = VerticalAlignment.Center
            });
            var selector = new OptionButton
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill
            };
            List<string> pieceIds = new();
            if (slot is AegisCustomizationSlot.Frame or AegisCustomizationSlot.ArmorPlate)
            {
                foreach (AegisPieceDefinition definition in AegisCustomizationManager.GetPieceDefinitions(slot))
                {
                    if (!unlockedPieces.Contains(definition.Id))
                        continue;

                    selector.AddItem(
                        $"{definition.DisplayName}  //  {definition.WeightClass}  //  {definition.MassKg:0} kg");
                    pieceIds.Add(definition.Id);
                }
            }
            else
            {
                foreach (AegisSetDefinition set in AegisCustomizationManager.AllSets.OrderBy(set => set.Archetype))
                {
                    if (!set.Pieces.TryGetValue(slot, out string? pieceId) ||
                        !unlockedPieces.Contains(pieceId))
                    {
                        continue;
                    }

                    AegisPieceDefinition definition = AegisCustomizationManager.GetPieceDefinition(pieceId);
                    selector.AddItem($"{set.DisplayName}  //  {definition.DisplayName}  //  {definition.WeightClass}");
                    pieceIds.Add(pieceId);
                }
            }
            if (pieceIds.Count == 0)
                throw new InvalidOperationException($"No unlocked A.E.G.I.S. pieces are available for slot '{slot}'.");

            if (_customization.EquippedPieces.TryGetValue(slot, out string? equippedPiece))
            {
                int selectedIndex = pieceIds.FindIndex(pieceId => pieceId == equippedPiece);
                selector.Select(Math.Max(0, selectedIndex));
            }
            selector.ItemSelected += index => OnPieceSelected(slot, pieceIds[(int)index]);
            row.AddChild(selector);
            _loadoutRows.AddChild(row);
        }
        _refreshing = false;
    }

    private void EnsureDefaultLoadout()
    {
        bool changed = false;
        AegisSetDefinition set = AegisCustomizationManager.GetSet(_customization.CurrentArchetype);
        foreach ((AegisCustomizationSlot slot, string pieceId) in set.Pieces)
        {
            if (!_customization.UnlockedPieces.Contains(pieceId, StringComparer.Ordinal))
            {
                if (!_customization.TryUnlockPiece(pieceId))
                    throw new InvalidOperationException($"Could not unlock default A.E.G.I.S. piece '{pieceId}'.");
                changed = true;
            }

            if (!_customization.EquippedPieces.ContainsKey(slot))
            {
                if (!_customization.TryEquip(slot, pieceId))
                    throw new InvalidOperationException($"Could not equip default A.E.G.I.S. piece '{pieceId}'.");
                changed = true;
            }
        }

        foreach ((AegisCustomizationSlot slot, string pieceId) in _customization.EquippedPieces)
        {
            if (!_progressStore.CurrentProgress.EquippedAegisPieces.TryGetValue(slot, out string? savedPiece) ||
                !string.Equals(savedPiece, pieceId, StringComparison.Ordinal))
            {
                changed = true;
            }
        }

        if (_coreSystem.CurrentProfile.Profile != set.CoreProfile)
        {
            if (!_coreSystem.TrySetArchetype(set.Archetype) ||
                !_coreSystem.TrySetCoreProfile(set.CoreProfile))
            {
                throw new InvalidOperationException($"Could not initialize core profile for '{set.DisplayName}'.");
            }
            changed = true;
        }

        if (changed)
        {
            _customization.SaveProgress(_progressStore.CurrentProgress);
            _coreSystem.SaveProgress(_progressStore.CurrentProgress);
            if (!_progressStore.Save())
            {
                _progressStore.Load();
                _customization.LoadProgress(_progressStore.CurrentProgress);
                _coreSystem.LoadProgress(_progressStore.CurrentProgress);
                GD.PushError("[A.E.G.I.S. Hangar] Could not persist the initial default loadout.");
            }
        }
    }

    private void OnArchetypeSelected(long index)
    {
        if (_refreshing)
            return;

        AegisArchetype archetype = (AegisArchetype)_archetypeSelector.GetItemId((int)index);
        if (!_customization.TrySelectSet(archetype))
            throw new InvalidOperationException($"A.E.G.I.S. archetype '{archetype}' could not be selected.");

        AegisSetDefinition set = AegisCustomizationManager.GetSet(archetype);
        foreach ((AegisCustomizationSlot slot, string pieceId) in set.Pieces)
        {
            _customization.TryUnlockPiece(pieceId);
            if (!_customization.TryEquip(slot, pieceId))
                throw new InvalidOperationException($"Could not equip A.E.G.I.S. chassis piece '{pieceId}'.");
        }

        if (_coreSystem.TrySetArchetype(archetype))
            _coreSystem.TrySetCoreProfile(set.CoreProfile);
        PersistLoadout();
        RefreshControls();
    }

    private void OnPieceSelected(AegisCustomizationSlot slot, string pieceId)
    {
        if (_refreshing)
            return;
        if (!_customization.TryEquip(slot, pieceId))
        {
            GD.PushError($"[A.E.G.I.S. Hangar] Could not equip piece '{pieceId}' in slot '{slot}'.");
            RefreshControls();
            return;
        }

        PersistLoadout();
        RefreshControls();
    }

    private async void OnColorSelected(long index)
    {
        if (_refreshing || index < 0 || index >= AegisColors.Length)
            return;

        string previousColor = _saveManager.CurrentData.AegisColor;
        string previousSchemaVersion = _saveManager.CurrentData.SchemaVersion;
        long previousSavedTimestamp = _saveManager.CurrentData.LastSavedTimestamp;
        string previousChecksum = _saveManager.CurrentData.Checksum;
        _saveManager.CurrentData.AegisColor = AegisColors[(int)index];
        _saveStatus.Text = "Saving A.E.G.I.S. paint...";
        if (!await _saveManager.SaveGameAsync())
        {
            _saveManager.CurrentData.AegisColor = previousColor;
            _saveManager.CurrentData.SchemaVersion = previousSchemaVersion;
            _saveManager.CurrentData.LastSavedTimestamp = previousSavedTimestamp;
            _saveManager.CurrentData.Checksum = previousChecksum;
            _saveStatus.Text = "Paint could not be saved; the previous finish was restored.";
            RefreshControls();
            return;
        }

        _saveStatus.Text = $"Paint saved: {_saveManager.CurrentData.AegisColor}.";
        _previewBinder.RefreshAssembly();
    }

    private void PersistLoadout()
    {
        _customization.SaveProgress(_progressStore.CurrentProgress);
        _coreSystem.SaveProgress(_progressStore.CurrentProgress);
        if (!_progressStore.Save())
        {
            _progressStore.Load();
            _customization.LoadProgress(_progressStore.CurrentProgress);
            _coreSystem.LoadProgress(_progressStore.CurrentProgress);
            _saveStatus.Text = "Loadout save failed; the last saved configuration was restored.";
            RefreshControls();
            _previewBinder.RefreshAssembly();
            return;
        }

        _saveStatus.Text = "Loadout saved to user://player_progress.json.";
        _previewBinder.RefreshAssembly();
    }

    private void Close()
    {
        EmitSignal(SignalName.Closed);
        QueueFree();
    }
}
