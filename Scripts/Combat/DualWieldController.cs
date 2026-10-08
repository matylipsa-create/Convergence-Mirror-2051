using Godot;
using ConquerOfDarkness;
using Sinerys.Vision.Systems;
using Sinerys.Vision.Progression;

namespace Sinerys.Vision.Combat;

[GlobalClass]
public partial class DualWieldController : Node
{
    [Signal]
    public delegate void WeaponFiredEventHandler();

    [Signal]
    public delegate void MutagenCastEventHandler(string mutagenId);

    [Signal]
    public delegate void MutagenCycledEventHandler(string mutagenId);

    [Export]
    public NodePath LeftHandPath { get; set; } = new("../CameraPivot/Camera3D/WeaponController");

    [Export]
    public NodePath RightHandPath { get; set; } = new("../CameraPivot/MutagenHand");

    private WeaponController? _leftHandWeapon;
    private Node3D? _rightHand;
    private MutagenSystem? _mutagens;
    private bool _ownsInputFocus;

    public string ActiveMutagenId => _mutagens?.ActiveMutagenId ?? string.Empty;

    public override void _Ready()
    {
        _leftHandWeapon = GetNodeOrNull<WeaponController>(LeftHandPath);
        _rightHand = GetNodeOrNull<Node3D>(RightHandPath);
        if (_leftHandWeapon is null || _rightHand is null)
        {
            throw new System.InvalidOperationException(
                "DualWieldController requires a weapon at LeftHandPath and a Node3D at RightHandPath.");
        }

        _mutagens = GetNode<MutagenSystem>("/root/MutagenSystem");
        _ownsInputFocus = GetParent() is Node parent && parent.IsInGroup("Player");
        if (_mutagens.ActiveMutagenId.Length == 0)
            _mutagens.SetActiveMutagen("mutagen_regeneration");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!_ownsInputFocus)
            return;

        if (@event.IsActionPressed("cast_mutagen") && !@event.IsEcho())
        {
            TryCastActiveMutagen();
            GetViewport().SetInputAsHandled();
        }
        else if (@event.IsActionPressed("cycle_mutagen") && !@event.IsEcho())
        {
            CycleMutagen();
            GetViewport().SetInputAsHandled();
        }
    }

    public bool FireWeapon(Vector3 direction)
    {
        if (_leftHandWeapon is null || direction.LengthSquared() <= 0.000001f)
            return false;

        _leftHandWeapon.Fire(direction);
        EmitSignal(SignalName.WeaponFired);
        return true;
    }

    public bool TryCastActiveMutagen()
    {
        if (_mutagens is null || string.IsNullOrEmpty(_mutagens.ActiveMutagenId))
            return false;

        string mutagenId = _mutagens.ActiveMutagenId;
        if (!_mutagens.TryActivate(mutagenId))
            return false;

        EmitSignal(SignalName.MutagenCast, mutagenId);
        MusicDirector? music = GetNodeOrNull<MusicDirector>(
            "/root/Orchestrator/MusicManager/MusicDirector");
        music?.NotifyGambitAction(new StringName(mutagenId));
        GetNode<FourthWallSystem>("/root/FourthWall").NotifyMutagenCast();
        return true;
    }

    public bool CycleMutagen()
    {
        if (_mutagens?.CycleMutagen() != true)
            return false;

        EmitSignal(SignalName.MutagenCycled, ActiveMutagenId);
        return true;
    }
}
