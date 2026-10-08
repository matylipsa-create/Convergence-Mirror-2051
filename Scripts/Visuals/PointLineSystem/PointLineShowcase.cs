using Godot;
using ConquerOfDarkness;

namespace Sinerys.Vision.Visuals.PointLineSystem;

[GlobalClass]
public partial class PointLineShowcase : Node3D
{
    private static readonly (string Id, float X)[] Demonstrations =
    {
        ("pointline_demo_cabin", -5.0f),
        ("pointline_demo_shelter", 0.0f),
        ("pointline_demo_tower", 5.0f)
    };

    private Node3D? _pointLineRoot;
    private Node3D? _traditionalRoot;
    private Label? _statusLabel;
    private float _labelTimer;

    public override void _Ready()
    {
        AddCamera();
        AddLighting();
        BuildPointLineStructures();
        BuildTraditionalStructures();
        AddStatusLabel();
        SetTraditionalVisible(false);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey key || !key.Pressed || key.Echo)
            return;

        if (key.Keycode == Key.F1)
        {
            SetTraditionalVisible(_pointLineRoot?.Visible == true);
            GetViewport().SetInputAsHandled();
        }
        else if (key.Keycode is Key.Key1 or Key.Key2 or Key.Key3)
        {
            Style style = key.Keycode switch
            {
                Key.Key1 => Style.CellShade,
                Key.Key2 => Style.PixelArt,
                _ => Style.LowPoly
            };
            GetNode<StyleManager>("/root/StyleManager").ApplyStyle(style);
            GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        _labelTimer -= (float)delta;
        if (_labelTimer > 0.0f || _statusLabel is null)
            return;

        _labelTimer = 0.25f;
        int drawCalls = Mathf.Max(
            0,
            (int)Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame));
        _statusLabel.Text =
            $"Point/line demo | Mode: {(_pointLineRoot?.Visible == true ? "MultiMesh" : "Traditional mesh")} " +
            $"| FPS: {Performance.GetMonitor(Performance.Monitor.TimeFps):F0} " +
            $"| Draw calls (frame total): {drawCalls}\n" +
            "F1: switch representation | 1: cel-shade | 2: pixel | 3: low-poly";
    }

    private void AddCamera()
    {
        var camera = new Camera3D
        {
            Name = "ShowcaseCamera",
            Position = new Vector3(0.0f, 6.0f, 24.0f),
            Current = true,
            Fov = 55.0f
        };
        AddChild(camera);
        camera.LookAt(new Vector3(0.0f, 1.6f, 0.0f));
    }

    private void AddLighting()
    {
        AddChild(new DirectionalLight3D
        {
            Name = "ShowcaseLight",
            RotationDegrees = new Vector3(-45.0f, -25.0f, 0.0f),
            ShadowEnabled = false,
            LightEnergy = 0.8f
        });
    }

    private void BuildPointLineStructures()
    {
        _pointLineRoot = new Node3D { Name = "PointLineStructures" };
        AddChild(_pointLineRoot);

        foreach ((string id, float x) in Demonstrations)
        {
            var builder = new StructureBuilder
            {
                Name = $"Builder_{id}",
                BuildPosition = new Vector3(x, 0.0f, 0.0f)
            };
            _pointLineRoot.AddChild(builder);
            builder.BuildAndAdd(id);
        }
    }

    private void BuildTraditionalStructures()
    {
        _traditionalRoot = new Node3D { Name = "TraditionalMeshStructures" };
        AddChild(_traditionalRoot);

        for (int index = 0; index < Demonstrations.Length; index++)
        {
            (string id, float x) = Demonstrations[index];
            var mesh = new MeshInstance3D
            {
                Name = $"Traditional_{id}",
                Position = new Vector3(x, 1.0f, 0.0f),
                Mesh = new BoxMesh
                {
                    Size = index == 2
                        ? new Vector3(1.6f, 4.2f, 1.6f)
                        : new Vector3(index == 1 ? 3.0f : 2.0f, index == 1 ? 2.2f : 1.8f, 2.0f)
                },
                MaterialOverride = new StandardMaterial3D
                {
                    AlbedoColor = index switch
                    {
                        0 => new Color(0.72f, 0.42f, 0.25f),
                        1 => new Color(0.42f, 0.57f, 0.52f),
                        _ => new Color(0.64f, 0.54f, 0.30f)
                    }
                }
            };
            _traditionalRoot.AddChild(mesh);
        }
    }

    private void AddStatusLabel()
    {
        var canvas = new CanvasLayer { Name = "ShowcaseOverlay" };
        AddChild(canvas);
        _statusLabel = new Label
        {
            Name = "Status",
            Position = new Vector2(16.0f, 16.0f),
            Size = new Vector2(1000.0f, 64.0f),
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        canvas.AddChild(_statusLabel);
    }

    private void SetTraditionalVisible(bool visible)
    {
        if (_traditionalRoot is not null)
            _traditionalRoot.Visible = visible;
        if (_pointLineRoot is not null)
            _pointLineRoot.Visible = !visible;
    }
}
