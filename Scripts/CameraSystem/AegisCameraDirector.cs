using Godot;

namespace Sinerys.Visuals;

[GlobalClass]
public partial class AegisCameraDirector : TacticalCamera
{
    public AegisCameraDirector()
    {
        TargetOffset = new Vector3(0.0f, 7.0f, 12.0f);
    }

    public override void _Ready()
    {
        bool hasTarget = GetNodeOrNull<Node3D>(TargetPath) is not null;
        base._Ready();
        if (hasTarget)
        {
            Current = true;
        }
    }
}
