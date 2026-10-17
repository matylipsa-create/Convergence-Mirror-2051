using System;
using Godot;

namespace ConquerOfDarkness.Core;

public partial class SceneVisualFixer : Node
{
    public override void _Ready()
    {
        if (GetParent() is not Node3D root)
        {
            GD.PushError($"{nameof(SceneVisualFixer)} requires a Node3D parent.");
            return;
        }

        GD.Print("[SceneVisualFixer] Checking scene visuals...");
        FixScene(root);
    }

    public void FixScene(Node3D root)
    {
        ArgumentNullException.ThrowIfNull(root);

        if (!ContainsNode<DirectionalLight3D>(root))
        {
            root.AddChild(new DirectionalLight3D
            {
                RotationDegrees = new Vector3(-45.0f, 30.0f, 0.0f),
                LightEnergy = 1.5f
            });
            GD.Print("[SceneVisualFixer] Added a directional light.");
        }

        if (!ContainsNode<WorldEnvironment>(root))
        {
            var environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky
                {
                    SkyMaterial = new ProceduralSkyMaterial()
                }
            };
            root.AddChild(new WorldEnvironment { Environment = environment });
            GD.Print("[SceneVisualFixer] Added a world environment.");
        }

        if (!ContainsPlaneMesh(root))
        {
            root.AddChild(new MeshInstance3D
            {
                Name = "Floor",
                Mesh = new PlaneMesh { Size = new Vector2(100.0f, 100.0f) }
            });
            GD.Print("[SceneVisualFixer] Added a floor mesh.");
        }
    }

    private static bool ContainsNode<TNode>(Node root)
        where TNode : Node
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is TNode || ContainsNode<TNode>(child))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsPlaneMesh(Node root)
    {
        foreach (Node child in root.GetChildren())
        {
            if (child is MeshInstance3D { Mesh: PlaneMesh } || ContainsPlaneMesh(child))
            {
                return true;
            }
        }

        return false;
    }
}
