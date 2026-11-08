using Godot;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace Convergence.Visuals;

[GlobalClass]
public partial class PointCloudManager : Node
{
    private const string TargetGroup = "PointCloudTargets";
    private const string RendererName = "PointCloudRenderer";

    public override void _Ready()
    {
        GetTree().NodeAdded += OnNodeAdded;
        foreach (Node node in GetTree().GetNodesInGroup(TargetGroup))
        {
            if (node is MeshInstance3D mesh)
                ApplyToMesh(mesh);
        }
    }

    public override void _ExitTree()
    {
        GetTree().NodeAdded -= OnNodeAdded;
    }

    private void OnNodeAdded(Node node)
    {
        if (node is MeshInstance3D mesh && mesh.IsInGroup(TargetGroup))
            CallDeferred(nameof(ApplyToMesh), mesh);
    }

    private static void ApplyToMesh(MeshInstance3D mesh)
    {
        if (!GodotObject.IsInstanceValid(mesh) || !mesh.IsInsideTree() ||
            mesh.GetNodeOrNull<PointCloudRenderer>(RendererName) is not null)
        {
            return;
        }

        var renderer = new PointCloudRenderer
        {
            Name = RendererName,
            SourceMeshPath = new NodePath(".."),
            DefaultPointSize = 0.035f,
            MaximumInstances = 96,
            DrawLines = true
        };
        mesh.AddChild(renderer);
    }
}
