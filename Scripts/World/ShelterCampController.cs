using Godot;
using System;
using System.Linq;
using ConquerOfDarkness;
using Sinerys.Vision.Core;
using Sinerys.Vision.Visuals.PointLineSystem;
using Sinerys.Vision.Vehicles;

namespace Sinerys.Vision.World;

public partial class ShelterCampController : Node3D
{
    private static readonly string[] StructureIds =
    {
        "pointline_demo_shelter",
        "pointline_demo_cabin",
        "pointline_demo_tower"
    };

    private static readonly Vector3[] StructurePositions =
    {
        new(-5.0f, 0.0f, 0.0f),
        new(0.0f, 0.0f, -3.0f),
        new(5.0f, 0.0f, 0.0f)
    };

    private static readonly string[] ModuleNames =
    {
        "SHELTER",
        "ADMINISTRATION",
        "R&D",
        "HANGAR"
    };

    private readonly Button[] _moduleButtons = new Button[4];
    private readonly string[] _moduleIds =
    {
        "armor",
        "weapons",
        "engine",
        "gadgets"
    };

    private VehicleManager _vehicles = null!;
    private Label _moduleTitle = null!;
    private Label _moduleDescription = null!;
    private Label _fleetSummary = null!;
    private VBoxContainer _vehicleChoices = null!;
    private OptionButton _paintSelector = null!;
    private OptionButton _decalSelector = null!;
    private OptionButton _slotSelector = null!;
    private OptionButton _moduleSelector = null!;
    private HBoxContainer _moduleConfigurationRow = null!;
    private Button _applyModuleButton = null!;
    private Button _launchButton = null!;
    private Control _modulePanel = null!;
    private ShelterManagementPanel _shelterPanel = null!;
    private Node3D _vehiclePreview = null!;
    private MeshInstance3D _vehiclePreviewBody = null!;
    private StandardMaterial3D _vehiclePreviewMaterial = null!;
    private Label3D _vehiclePreviewLabel = null!;

    public override void _Ready()
    {
        _vehicles = VehicleManager.Instance
            ?? throw new InvalidOperationException("Shelter camp requires the VehicleManager autoload.");
        BuildPointLineCamp();
        BuildInterface();
        ShowModule(1);
    }

    private void BuildPointLineCamp()
    {
        var camera = new Camera3D
        {
            Position = new Vector3(12.0f, 15.0f, 17.0f),
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = 25.0f,
            Current = true
        };
        AddChild(camera);
        camera.LookAt(new Vector3(0.0f, 1.0f, 0.0f));

        var environment = new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.018f, 0.035f, 0.045f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.35f, 0.55f, 0.54f),
                AmbientLightEnergy = 0.7f
            }
        };
        AddChild(environment);
        AddChild(new DirectionalLight3D
        {
            Rotation = new Vector3(-0.82f, 0.55f, 0.0f),
            LightEnergy = 1.15f
        });

        var ground = new MeshInstance3D
        {
            Position = new Vector3(0.0f, -0.25f, 0.0f),
            Mesh = new PlaneMesh { Size = new Vector2(24.0f, 20.0f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.035f, 0.075f, 0.08f),
                Roughness = 1.0f
            }
        };
        AddChild(ground);

        for (int index = 0; index < StructureIds.Length; index++)
        {
            var builder = new StructureBuilder
            {
                Name = $"StructureBuilder{index}",
                BuildPosition = StructurePositions[index]
            };
            AddChild(builder);
            builder.BuildAndAdd(StructureIds[index]);
        }

        BuildVehiclePreview();
    }

    private void BuildInterface()
    {
        var canvas = new CanvasLayer();
        AddChild(canvas);
        var backdrop = new ColorRect
        {
            Color = new Color(0.008f, 0.018f, 0.024f, 0.86f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        canvas.AddChild(backdrop);

        var layout = new VBoxContainer
        {
            Position = new Vector2(24.0f, 20.0f),
            Size = new Vector2(610.0f, 690.0f)
        };
        layout.AddThemeConstantOverride("separation", 12);
        canvas.AddChild(layout);

        var heading = new Label
        {
            Text = "SHELTER CAMP  //  FIELD OPERATIONS",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        heading.AddThemeColorOverride("font_color", new Color(0.36f, 0.95f, 0.79f));
        heading.AddThemeFontSizeOverride("font_size", 25);
        layout.AddChild(heading);

        var moduleRow = new HBoxContainer();
        moduleRow.AddThemeConstantOverride("separation", 6);
        layout.AddChild(moduleRow);
        for (int index = 0; index < _moduleButtons.Length; index++)
        {
            int moduleIndex = index;
            var button = new Button
            {
                Text = ModuleNames[index],
                ToggleMode = true,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            button.Pressed += () => ShowModule(moduleIndex);
            _moduleButtons[index] = button;
            moduleRow.AddChild(button);
        }

        _modulePanel = new VBoxContainer();
        _modulePanel.AddThemeConstantOverride("separation", 10);
        layout.AddChild(_modulePanel);
        _moduleTitle = new Label();
        _moduleTitle.AddThemeColorOverride("font_color", new Color(0.95f, 0.7f, 0.31f));
        _moduleTitle.AddThemeFontSizeOverride("font_size", 20);
        _modulePanel.AddChild(_moduleTitle);
        _moduleDescription = new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0.0f, 72.0f)
        };
        _moduleDescription.AddThemeColorOverride("font_color", new Color(0.8f, 0.87f, 0.88f));
        _modulePanel.AddChild(_moduleDescription);

        _vehicleChoices = new VBoxContainer();
        _vehicleChoices.AddThemeConstantOverride("separation", 4);
        _modulePanel.AddChild(_vehicleChoices);
        _fleetSummary = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _modulePanel.AddChild(_fleetSummary);

        var customizeRow = new HBoxContainer();
        customizeRow.AddThemeConstantOverride("separation", 6);
        _modulePanel.AddChild(customizeRow);
        _paintSelector = CreateOptions(customizeRow, "Amber", "Jade", "Azure", "Vermilion", "Ivory");
        _paintSelector.ItemSelected += index =>
        {
            _vehicles.ApplyPaintPreset((int)index);
            RefreshHangar();
        };
        _decalSelector = CreateOptions(customizeRow, "No decal", "Grid", "Chevron", "Signal", "Route");
        _decalSelector.ItemSelected += index =>
        {
            _vehicles.ApplyDecal((int)index);
            RefreshHangar();
        };

        _moduleConfigurationRow = new HBoxContainer();
        _moduleConfigurationRow.AddThemeConstantOverride("separation", 6);
        _modulePanel.AddChild(_moduleConfigurationRow);
        _slotSelector = CreateOptions(_moduleConfigurationRow, "armor", "weapons", "engine", "gadgets", "shield");
        _moduleSelector = CreateOptions(
            _moduleConfigurationRow,
            "Reinforced plating",
            "Pulse array",
            "Vector drive",
            "Field kit",
            "Shield matrix");
        _slotSelector.Select(0);
        _moduleSelector.Select(0);
        _slotSelector.ItemSelected += index => _moduleSelector.Select((int)index);
        _applyModuleButton = new Button { Text = "INSTALL MODULE" };
        _applyModuleButton.Pressed += ApplySelectedModule;
        _moduleConfigurationRow.AddChild(_applyModuleButton);

        _launchButton = new Button
        {
            Text = "LAUNCH ARCADE RUN  [E]",
            CustomMinimumSize = new Vector2(0.0f, 44.0f)
        };
        _launchButton.Pressed += LaunchSelectedVehicle;
        _modulePanel.AddChild(_launchButton);
        _modulePanel.Visible = true;

        var campaignButton = new Button { Text = "RETURN TO CAMPAIGN MAP" };
        campaignButton.Pressed += ReturnToCampaign;
        layout.AddChild(campaignButton);
        var menuButton = new Button { Text = "MAIN MENU" };
        menuButton.Pressed += ReturnToMainMenu;
        layout.AddChild(menuButton);

        _shelterPanel = new ShelterManagementPanel();
        _shelterPanel.Closed += () => _modulePanel.Visible = true;
        canvas.AddChild(_shelterPanel);
    }

    private void ShowModule(int moduleIndex)
    {
        for (int index = 0; index < _moduleButtons.Length; index++)
            _moduleButtons[index].ButtonPressed = index == moduleIndex;

        bool isHangar = moduleIndex == 3;
        _vehicleChoices.Visible = isHangar;
        _fleetSummary.Visible = moduleIndex != 0;
        _paintSelector.Visible = isHangar;
        _decalSelector.Visible = isHangar;
        _moduleConfigurationRow.Visible = isHangar;
        _launchButton.Visible = isHangar;
        _applyModuleButton.Visible = isHangar;

        switch (moduleIndex)
        {
            case 0:
                _moduleTitle.Text = "SHELTER  //  SQUAD & SUPPLIES";
                _moduleDescription.Text = "Review the active roster, configure field kits, and recruit available operators.";
                _shelterPanel.Open();
                _modulePanel.Visible = false;
                break;
            case 1:
                _modulePanel.Visible = true;
                _moduleTitle.Text = "ADMINISTRATION  //  CAMPAIGN STATUS";
                _moduleDescription.Text = "Coordinate deployment from the campaign map. Mission completion, roster state, and resources remain managed by the existing campaign systems.";
                _fleetSummary.Text = $"OPERATION  {GlobalManager.Instance.CurrentMissionIndex + 1:00}    SCORE  {GlobalManager.Instance.PlayerScore:N0}\nSCRAP  {Orchestrator.Instance?.Scrap ?? 0:N0}";
                break;
            case 2:
                _modulePanel.Visible = true;
                _moduleTitle.Text = "R&D  //  MUTAGEN LAB";
                _moduleDescription.Text = "The current mutagen and EVE systems remain active. Use the field kit before launch; laboratory progression continues through the progression system.";
                _fleetSummary.Text = "5 BASE MUTAGENS    •    EVE REGENERATION    •    PROCEDURAL MUTATION VISUALS";
                break;
            default:
                _modulePanel.Visible = true;
                _moduleTitle.Text = "HANGAR  //  VEHICLE CONFIGURATION";
                _moduleDescription.Text = "Choose a chassis, install a supported module, tune its paint and decal, then deploy into a three-node arcade route.";
                RefreshHangar();
                break;
        }
    }

    private void RefreshHangar()
    {
        if (_fleetSummary is null)
            return;

        foreach (Node child in _vehicleChoices.GetChildren())
            child.QueueFree();

        foreach (VehicleChassisData vehicle in _vehicles.Fleet)
        {
            string vehicleId = vehicle.Id;
            var choice = new Button
            {
                Text = $"{(vehicle.Id == _vehicles.SelectedVehicle.Id ? "▶ " : "   ")}{vehicle.DisplayName}  //  {vehicle.Category.ToUpperInvariant()}",
                Alignment = HorizontalAlignment.Left
            };
            choice.Pressed += () =>
            {
                if (_vehicles.TrySelectVehicle(vehicleId))
                    RefreshHangar();
            };
            _vehicleChoices.AddChild(choice);
        }

        VehicleChassisData selected = _vehicles.SelectedVehicle;
        RefreshVehiclePreview(selected);
        _fleetSummary.Text =
            $"{selected.Role}\n" +
            $"TERRAIN  {string.Join(" / ", selected.Terrains).ToUpperInvariant()}\n" +
            $"ARMOR  {selected.GetStat("armor"):F0}    FIREPOWER  {selected.GetStat("firepower"):F0}    " +
            $"SPEED  {selected.GetStat("speed"):F0}    SHIELD  {selected.GetStat("shield"):F0}\n" +
            $"SLOTS  {string.Join("  •  ", selected.Slots.Select(slot => $"{slot.Key}:{slot.Value}"))}\n" +
            $"PAINT  {selected.Customization.PrimaryColor}    DECAL  {selected.Customization.Decal ?? "none"}";
    }

    private void BuildVehiclePreview()
    {
        _vehiclePreview = new Node3D
        {
            Name = "HangarVehiclePreview",
            Position = new Vector3(8.0f, 1.0f, 4.0f)
        };
        AddChild(_vehiclePreview);

        _vehiclePreviewMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.84f, 0.55f, 0.2f),
            Metallic = 0.3f,
            Roughness = 0.45f,
            EmissionEnabled = true,
            Emission = new Color(0.16f, 0.1f, 0.04f)
        };
        _vehiclePreviewBody = new MeshInstance3D
        {
            Name = "VehicleBody",
            Mesh = new BoxMesh { Size = new Vector3(1.5f, 0.55f, 2.0f) },
            MaterialOverride = _vehiclePreviewMaterial
        };
        _vehiclePreview.AddChild(_vehiclePreviewBody);

        PointInstanceData[] points =
        {
            new(new Vector3(-0.75f, -0.275f, -1.0f), Colors.Cyan, 0.12f),
            new(new Vector3(0.75f, -0.275f, -1.0f), Colors.Cyan, 0.12f),
            new(new Vector3(0.75f, 0.275f, -1.0f), Colors.Cyan, 0.12f),
            new(new Vector3(-0.75f, 0.275f, -1.0f), Colors.Cyan, 0.12f),
            new(new Vector3(-0.75f, -0.275f, 1.0f), Colors.Cyan, 0.12f),
            new(new Vector3(0.75f, -0.275f, 1.0f), Colors.Cyan, 0.12f),
            new(new Vector3(0.75f, 0.275f, 1.0f), Colors.Cyan, 0.12f),
            new(new Vector3(-0.75f, 0.275f, 1.0f), Colors.Cyan, 0.12f)
        };
        LineInstanceData[] lines =
        {
            new(0, 1, new Color(0.34f, 0.96f, 0.82f), 0.045f),
            new(1, 2, new Color(0.34f, 0.96f, 0.82f), 0.045f),
            new(2, 3, new Color(0.34f, 0.96f, 0.82f), 0.045f),
            new(3, 0, new Color(0.34f, 0.96f, 0.82f), 0.045f),
            new(4, 5, new Color(0.34f, 0.96f, 0.82f), 0.045f),
            new(5, 6, new Color(0.34f, 0.96f, 0.82f), 0.045f),
            new(6, 7, new Color(0.34f, 0.96f, 0.82f), 0.045f),
            new(7, 4, new Color(0.34f, 0.96f, 0.82f), 0.045f),
            new(0, 4, new Color(0.95f, 0.7f, 0.31f), 0.045f),
            new(1, 5, new Color(0.95f, 0.7f, 0.31f), 0.045f),
            new(2, 6, new Color(0.95f, 0.7f, 0.31f), 0.045f),
            new(3, 7, new Color(0.95f, 0.7f, 0.31f), 0.045f)
        };
        var pointRenderer = new PointCloudRenderer { Name = "VehiclePoints" };
        pointRenderer.SetPoints(points);
        var lineRenderer = new LineChainRenderer { Name = "VehicleOutline" };
        lineRenderer.SetGeometry(points, lines);
        _vehiclePreview.AddChild(pointRenderer);
        _vehiclePreview.AddChild(lineRenderer);

        _vehiclePreviewLabel = new Label3D
        {
            Name = "VehicleName",
            Position = new Vector3(0.0f, 0.8f, 0.0f),
            FontSize = 30,
            OutlineSize = 4,
            Modulate = new Color(0.84f, 0.94f, 0.92f)
        };
        _vehiclePreview.AddChild(_vehiclePreviewLabel);
    }

    private void RefreshVehiclePreview(VehicleChassisData vehicle)
    {
        Color paint = Color.FromHtml(vehicle.Customization.PrimaryColor);
        _vehiclePreviewMaterial.AlbedoColor = paint;
        _vehiclePreviewMaterial.Emission = paint * 0.16f;
        _vehiclePreview.Scale = vehicle.Category switch
        {
            "land" => new Vector3(0.82f, 0.72f, 1.22f),
            "amphibious" => new Vector3(1.18f, 1.0f, 1.2f),
            "hover" => new Vector3(1.0f, 0.58f, 1.0f),
            "interdimensional" => new Vector3(0.78f, 1.05f, 1.32f),
            _ => Vector3.One
        };
        _vehiclePreviewLabel.Text =
            $"{vehicle.DisplayName.ToUpperInvariant()}\n{vehicle.Customization.Decal?.ToUpperInvariant() ?? "NO DECAL"}";
    }

    private void ApplySelectedModule()
    {
        string slot = _moduleIds[Mathf.Clamp((int)_slotSelector.Selected, 0, _moduleIds.Length - 1)];
        string module = _moduleSelector.GetItemText(_moduleSelector.Selected);
        if (_vehicles.TryApplyModule(slot, module))
            RefreshHangar();
    }

    private void LaunchSelectedVehicle()
    {
        _vehicles.SetReturnToShelterAfterStage(true);
        GlobalManager.Instance.StartVehicleBonus();
        SceneTransitionManager.Instance.TransitionToVehicleBonus(TransitionType.VehicleLaunch);
    }

    private void ReturnToCampaign()
    {
        GlobalManager.Instance.StartCampaign();
        SceneTransitionManager.Instance.TransitionToCampaignMap();
    }

    private void ReturnToMainMenu() =>
        SceneTransitionManager.Instance.TransitionToMainMenu();

    private static OptionButton CreateOptions(HBoxContainer parent, params string[] values)
    {
        var selector = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        foreach (string value in values)
            selector.AddItem(value);
        parent.AddChild(selector);
        return selector;
    }
}
