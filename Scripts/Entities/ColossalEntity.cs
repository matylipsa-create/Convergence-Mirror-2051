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

    [Export(PropertyHint.Range, "0.0,10000.0,0.1")]
    public float ColossalAttackDamage { get; set; } = 20.0f;

    [Export]
    public Godot.Collections.Dictionary<StringName, float> WeakPointMultipliers { get; set; } = new();

    [Export]
    public Godot.Collections.Array<StringName> AttackPatterns { get; set; } = new()
    {
        new StringName("stomp"),
        new StringName("distortion_pulse")
    };

    private int _weakPointCount;
    private float _attackTimer;

    protected override bool UsesAutomaticAttack => false;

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
        EmitSignal(SignalName.AttackRequested, Target);
        if (P2PNetworkManager.Instance is { IsNetworkActive: true })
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

    public void ApplyWeakPointDamage(ColossalWeakPoint weakPoint, float amount)
    {
        ApplyDamage(amount * GetWeakPointMultiplier(weakPoint));
    }

    public void ApplyWeakPointDamage(
        Godot.Collections.Array<ColossalWeakPoint> weakPoints,
        float amount)
    {
        float multiplier = 1.0f;
        bool foundWeakPoint = false;
        foreach (ColossalWeakPoint weakPoint in weakPoints)
        {
            if (!GodotObject.IsInstanceValid(weakPoint) ||
                weakPoint.GetParent() != this ||
                weakPoint.IsDepleted)
            {
                continue;
            }

            multiplier = foundWeakPoint
                ? Mathf.Max(multiplier, GetWeakPointMultiplier(weakPoint))
                : GetWeakPointMultiplier(weakPoint);
            foundWeakPoint = true;
            weakPoint.ApplyDamageWithoutBossDamage(amount);
        }

        if (foundWeakPoint)
        {
            ApplyDamage(amount * multiplier);
        }
    }

    protected override void OnAttackRequested(Node3D requestedTarget)
    {
        float attackRangeSquared = ColossalAttackRange * ColossalAttackRange;
        Godot.Collections.Array<Node3D> damagedTargets = new();
        foreach (Node node in GetTree().GetNodesInGroup("Player"))
        {
            if (node is not Node3D target ||
                target.GlobalPosition.DistanceSquaredTo(GlobalPosition) > attackRangeSquared ||
                target is not IDamageReceiver receiver)
            {
                continue;
            }

            receiver.ApplyDamage(ColossalAttackDamage);
            damagedTargets.Add(target);
        }

        EmitSignal(SignalName.AttackResolved, damagedTargets);
    }

    private float GetWeakPointMultiplier(ColossalWeakPoint weakPoint)
    {
        if (WeakPointMultipliers.TryGetValue(weakPoint.Name, out float multiplier))
        {
            return Mathf.Max(0.0f, multiplier);
        }

        return Mathf.Max(0.0f, weakPoint.DamageMultiplier);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void BroadcastAttackRpc(StringName pattern, Vector3 targetPosition)
    {
        if (!NetworkValueValidation.IsFinite(targetPosition))
        {
            return;
        }

        EmitSignal(SignalName.AttackPattern, pattern, targetPosition);
    }
}
