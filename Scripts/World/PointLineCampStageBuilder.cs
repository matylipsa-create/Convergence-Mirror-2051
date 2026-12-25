using Godot;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace Sinerys.Vision.World;

public partial class PointLineCampStageBuilder : Node3D
{
    private static readonly (string Id, Vector3 Position)[] Structures =
    {
        ("pointline_demo_shelter", new Vector3(-5.0f, 0.0f, 0.0f)),
        ("pointline_demo_cabin", new Vector3(0.0f, 0.0f, -3.0f)),
        ("pointline_demo_tower", new Vector3(5.0f, 0.0f, 0.0f))
    };

    public override void _Ready()
    {
        BuildCamera();
        BuildEnvironment();
        BuildGround();
        BuildGrid();
        BuildWalls();
        BuildStructures();
    }

    private void BuildCamera()
    {
        var camera = new Camera3D
        {
            Name = "CampCamera",
            Position = new Vector3(12.0f, 15.0f, 17.0f),
            Projection = Camera3D.ProjectionType.Orthogonal,
            Size = 25.0f,
            Current = true
        };
        AddChild(camera);
        camera.LookAt(new Vector3(0.0f, 1.0f, 0.0f));
    }

    private void BuildEnvironment()
    {
        AddChild(new WorldEnvironment
        {
            Name = "CampEnvironment",
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.018f, 0.035f, 0.045f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.35f, 0.55f, 0.54f),
                AmbientLightEnergy = 0.7f
            }
        });
        AddChild(new DirectionalLight3D
        {
            Name = "CampLight",
            Rotation = new Vector3(-0.82f, 0.55f, 0.0f),
            LightEnergy = 1.15f
        });
    }

    private void BuildGround()
    {
        AddChild(new MeshInstance3D
        {
            Name = "CampGround",
            Position = new Vector3(0.0f, -0.25f, 0.0f),
            Mesh = new PlaneMesh { Size = new Vector2(24.0f, 20.0f) },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.035f, 0.075f, 0.08f),
                Roughness = 1.0f
            }
        });
    }

    private void BuildGrid()
    {
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(0.15f, 0.42f, 0.43f, 0.36f),
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha
        };
        var grid = new ImmediateMesh();
        grid.SurfaceBegin(Mesh.PrimitiveType.Lines, material);
        for (int coordinate = -10; coordinate <= 10; coordinate++)
        {
            grid.SurfaceAddVertex(new Vector3(coordinate, -0.23f, -10.0f));
            grid.SurfaceAddVertex(new Vector3(coordinate, -0.23f, 10.0f));
            grid.SurfaceAddVertex(new Vector3(-10.0f, -0.23f, coordinate));
            grid.SurfaceAddVertex(new Vector3(10.0f, -0.23f, coordinate));
        }
        grid.SurfaceEnd();
        AddChild(new MeshInstance3D { Name = "CampGrid", Mesh = grid });
    }

    private void BuildWalls()
    {
        var wallMaterial = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.055f, 0.16f, 0.17f),
            Roughness = 1.0f
        };
        AddWall("NorthWall", new Vector3(0.0f, 1.5f, -10.0f), new Vector3(20.0f, 3.0f, 0.2f), wallMaterial);
        AddWall("WestWall", new Vector3(-10.0f, 1.5f, 0.0f), new Vector3(0.2f, 3.0f, 20.0f), wallMaterial);
        AddWall("EastWall", new Vector3(10.0f, 1.5f, 0.0f), new Vector3(0.2f, 3.0f, 20.0f), wallMaterial);
    }

    private void AddWall(string wallName, Vector3 position, Vector3 size, StandardMaterial3D material)
    {
        AddChild(new MeshInstance3D
        {
            Name = wallName,
            Position = position,
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = material
        });
    }

    private void BuildStructures()
    {
        foreach ((string id, Vector3 position) in Structures)
        {
            var builder = new StructureBuilder
            {
                Name = $"StructureBuilder_{id}",
                BuildPosition = position
            };
            AddChild(builder);
            builder.BuildAndAdd(id);
        }
    }
}
