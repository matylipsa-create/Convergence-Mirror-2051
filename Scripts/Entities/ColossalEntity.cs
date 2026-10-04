using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class ColossalEntity : MobileEntityController
{
    [Signal]
    public delegate void AttackPatternEventHandler(StringName pattern, Vector3 targetPosition);

    [Signal]
    public delegate void WeakPointCountChangedEventHandler(int remaining);

    [Export(PropertyHint.Range, "0.1,60.0,0.1")]
    public float AttackInterval { get; set; } = 4.0f;

    [Export(PropertyHint.Range, "0.1,200.0,0.1")]
    public float ColossalAttackRange { get; set; } = 20.0f;

    [Export]
    public Godot.Collections.Array<StringName> AttackPatterns { get; set; } = new()
    {
        new StringName("stomp"),
        new StringName("distortion_pulse")
    };

    private int _weakPointCount;
    private float _attackTimer;

    public override void _Ready()
    {
        base._Ready();
        AddToGroup("ColossalEntities");
        AttackInterval = Mathf.Max(0.1f, AttackInterval);
        _attackTimer = AttackInterval;
    }

    public override void _Process(double delta)
    {
        if (P2PNetworkManager.Instance is { IsNetworkActive: true, IsHost: false })
        {
            return;
        }

        if (Target is null || !GodotObject.IsInstanceValid(Target))
        {
            return;
        }

        _attackTimer -= (float)delta;
        if (_attackTimer > 0.0f)
        {
            return;
        }

        _attackTimer = AttackInterval;
        Vector3 targetPosition = Target.GlobalPosition;
        if (GlobalPosition.DistanceSquaredTo(targetPosition) > ColossalAttackRange * ColossalAttackRange ||
            AttackPatterns.Count == 0)
        {
            return;
        }

        StringName pattern = AttackPatterns[GD.RandRange(0, AttackPatterns.Count - 1)];
        if (Multiplayer.HasMultiplayerPeer())
        {
            Rpc(MethodName.BroadcastAttackRpc, pattern, targetPosition);
        }
        else
        {
            EmitSignal(SignalName.AttackPattern, pattern, targetPosition);
        }
    }

    public void RegisterWeakPoint(ColossalWeakPoint weakPoint)
    {
        _weakPointCount++;
        EmitSignal(SignalName.WeakPointCountChanged, _weakPointCount);
    }

    public void WeakPointDepleted(ColossalWeakPoint weakPoint)
    {
        _weakPointCount = Mathf.Max(0, _weakPointCount - 1);
        EmitSignal(SignalName.WeakPointCountChanged, _weakPointCount);
        Orchestrator.Instance?.RaiseGameEvent(
            new StringName("boss.weak_point_destroyed"), Variant.From(_weakPointCount));
    }

    public void ApplyWeakPointDamage(float amount)
    {
        ApplyDamage(amount);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BroadcastAttackRpc(StringName pattern, Vector3 targetPosition)
    {
        EmitSignal(SignalName.AttackPattern, pattern, targetPosition);
    }
}
