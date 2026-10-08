using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ConquerOfDarkness;

public enum SquadRole
{
    Automatic,
    Cover,
    FlankerLeft,
    FlankerRight,
    Support
}

[GlobalClass]
public partial class SquadController : Node3D
{
    private const float UpdateIntervalSeconds = 0.25f;
    private readonly List<Node3D> _members = new();
    private readonly Dictionary<EnemyController, EnemyController.DestroyedEventHandler> _deathHandlers = new();
    private Node3D? _focusTarget;
    private float _updateTimer;
    private float _peekTimer;
    private bool _peekOut;
    private bool _retreating;

    [Export(PropertyHint.Range, "1.0,100.0,0.5")]
    public float CoverSearchRadius { get; set; } = 25.0f;

    [Export(PropertyHint.Range, "0.0,1.0,0.05")]
    public float Aggro { get; set; } = 0.5f;

    [Export(PropertyHint.Range, "0.1,5.0,0.1")]
    public float RetreatDistance { get; set; } = 8.0f;

    public IReadOnlyList<Node3D> Members => _members;
    public bool IsRetreating => _retreating;

    [Signal]
    public delegate void SquadStateChangedEventHandler(StringName state);

    [Signal]
    public delegate void MemberDownEventHandler(StringName memberId);

    public override void _Ready()
    {
        foreach (Node3D member in _members)
        {
            if (GodotObject.IsInstanceValid(member))
                member.SetMeta("SquadController", GetPath());
        }
    }

    public void AddMember(Node3D member, SquadRole role = SquadRole.Automatic)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (!GodotObject.IsInstanceValid(member))
            throw new ArgumentException("Squad member is no longer valid.", nameof(member));
        if (_members.Contains(member))
            return;

        _members.Add(member);
        member.AddToGroup("SquadMembers");
        member.SetMeta("SquadRole", (int)role);
        if (IsInsideTree())
            member.SetMeta("SquadController", GetPath());
        if (member is EnemyController enemy)
        {
            EnemyController.DestroyedEventHandler handler = () => OnMemberDown(enemy);
            _deathHandlers.Add(enemy, handler);
            enemy.Destroyed += handler;
        }
        EmitSignal(SignalName.SquadStateChanged, new StringName("member_added"));
    }

    public override void _ExitTree()
    {
        foreach ((EnemyController enemy, EnemyController.DestroyedEventHandler handler) in _deathHandlers)
        {
            if (GodotObject.IsInstanceValid(enemy))
                enemy.Destroyed -= handler;
        }

        foreach (Node3D member in _members)
        {
            if (GodotObject.IsInstanceValid(member))
            {
                member.RemoveFromGroup("SquadMembers");
                if (member.HasMeta("SquadController"))
                    member.RemoveMeta("SquadController");
            }
        }

        _deathHandlers.Clear();
        _members.Clear();
    }

    public bool RemoveMember(Node3D member)
    {
        if (!_members.Remove(member))
            return false;

        if (GodotObject.IsInstanceValid(member))
        {
            member.RemoveFromGroup("SquadMembers");
            member.RemoveMeta("SquadController");
        }
        if (member is EnemyController enemy &&
            _deathHandlers.Remove(enemy, out EnemyController.DestroyedEventHandler? handler) &&
            GodotObject.IsInstanceValid(enemy))
        {
            enemy.Destroyed -= handler;
        }

        EmitSignal(SignalName.SquadStateChanged, new StringName("member_removed"));
        return true;
    }

    public void SetFocusTarget(Node3D? target)
    {
        if (target is not null && !GodotObject.IsInstanceValid(target))
            throw new ArgumentException("Focus target is no longer valid.", nameof(target));

        _focusTarget = target;
        EmitSignal(SignalName.SquadStateChanged, new StringName("focus_changed"));
    }

    public void SetAggro(float aggro)
    {
        if (!float.IsFinite(aggro))
            throw new ArgumentOutOfRangeException(nameof(aggro));

        Aggro = Mathf.Clamp(aggro, 0.0f, 1.0f);
        if (Aggro < 0.2f)
            SetRetreating(true);
        else if (Aggro > 0.65f)
            SetRetreating(false);
    }

    public void SetRetreating(bool retreating)
    {
        if (_retreating == retreating)
            return;

        _retreating = retreating;
        EmitSignal(SignalName.SquadStateChanged,
            new StringName(retreating ? "retreating" : "advancing"));
    }

    public override void _Process(double delta)
    {
        _updateTimer -= (float)delta;
        _peekTimer -= (float)delta;
        if (_peekTimer <= 0.0f)
        {
            _peekTimer = 1.25f;
            _peekOut = !_peekOut;
        }

        if (_updateTimer > 0.0f)
            return;

        _updateTimer = UpdateIntervalSeconds;
        UpdateSquadNow();
    }

    public void UpdateSquadNow()
    {
        _members.RemoveAll(member => !GodotObject.IsInstanceValid(member));
        if (_focusTarget is null || !GodotObject.IsInstanceValid(_focusTarget))
            _focusTarget = FindMostDangerousEnemy();

        for (int index = 0; index < _members.Count; index++)
            UpdateMember(_members[index], index);
    }

    private void UpdateMember(Node3D member, int index)
    {
        if (_focusTarget is null)
        {
            member.SetMeta("SquadAggro", Aggro);
            return;
        }

        member.SetMeta("SquadAggro", Aggro);
        if (_retreating)
        {
            Vector3 retreatDirection = (member.GlobalPosition - _focusTarget.GlobalPosition).Normalized();
            if (retreatDirection.LengthSquared() <= 0.0001f)
                retreatDirection = member.GlobalBasis.Z;

            Vector3 retreatPosition = member.GlobalPosition + retreatDirection * RetreatDistance;
            AssignNavigationTarget(member, retreatPosition, "retreat");
            SetPeek(member, false, 0.0f);
            return;
        }

        SquadRole role = GetRole(member, index);
        if (role == SquadRole.Cover)
        {
            Node3D? cover = FindCover(member);
            if (cover is not null)
            {
                AssignNavigationTarget(member, cover.GlobalPosition, "cover");
                bool canPeek = _peekOut && HasLineOfSight(member, _focusTarget);
                float lean = canPeek ? (index % 2 == 0 ? 1.0f : -1.0f) * 0.18f : 0.0f;
                SetPeek(member, canPeek, lean);
                return;
            }
        }

        if (role is SquadRole.FlankerLeft or SquadRole.FlankerRight)
        {
            float flankSign = role == SquadRole.FlankerLeft ? -1.0f : 1.0f;
            Vector3 flankOffset = _focusTarget.GlobalBasis.X * flankSign * 4.0f;
            Vector3 flankTarget = _focusTarget.GlobalPosition + flankOffset;
            AssignNavigationTarget(member, flankTarget, "flank");
        }
        else
        {
            AssignNavigationTarget(member, _focusTarget.GlobalPosition, "engage");
        }

        SetPeek(member, false, 0.0f);
    }

    private void OnMemberDown(EnemyController enemy)
    {
        StringName memberId = new(enemy.Name.ToString());
        EmitSignal(SignalName.MemberDown, memberId);
        foreach (Node3D member in _members)
        {
            if (member == enemy || !GodotObject.IsInstanceValid(member))
                continue;

            member.GetNodeOrNull<MemoryComponent>("MemoryComponent")?.RecordAllyDown(memberId);
        }
    }

    private Node3D? FindCover(Node3D member)
    {
        if (!member.IsInsideTree())
            return null;

        Node3D? bestCover = null;
        float bestDistance = CoverSearchRadius * CoverSearchRadius;
        foreach (Node node in member.GetTree().GetNodesInGroup("Cover"))
        {
            if (node is not Node3D cover || !GodotObject.IsInstanceValid(cover))
                continue;

            float distance = member.GlobalPosition.DistanceSquaredTo(cover.GlobalPosition);
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            bestCover = cover;
        }

        return bestCover;
    }

    private Node3D? FindMostDangerousEnemy()
    {
        if (!IsInsideTree())
            return null;

        return GetTree().GetNodesInGroup("Enemies")
            .OfType<Node3D>()
            .Where(enemy => GodotObject.IsInstanceValid(enemy) &&
                !_members.Contains(enemy))
            .OrderByDescending(ThreatScore)
            .ThenBy(enemy => GlobalPosition.DistanceSquaredTo(enemy.GlobalPosition))
            .FirstOrDefault();
    }

    private static SquadRole GetRole(Node3D member, int index)
    {
        if (member.HasMeta("SquadRole"))
        {
            int role = member.GetMeta("SquadRole").AsInt32();
            if (Enum.IsDefined(typeof(SquadRole), role) && role != (int)SquadRole.Automatic)
                return (SquadRole)role;
        }

        return index switch
        {
            0 => SquadRole.Cover,
            1 => SquadRole.FlankerLeft,
            2 => SquadRole.FlankerRight,
            _ => SquadRole.Support
        };
    }

    private static float ThreatScore(Node3D enemy)
    {
        if (enemy is EnemyController controller)
            return controller.AttackDamage + controller.CalculateAggression() * 10.0f;
        if (enemy.HasMeta("ThreatScore"))
        {
            Variant score = enemy.GetMeta("ThreatScore");
            if (score.VariantType is Variant.Type.Float or Variant.Type.Int)
                return score.AsSingle();
        }

        return 0.0f;
    }

    private static bool HasLineOfSight(Node3D observer, Node3D target)
    {
        if (!observer.IsInsideTree())
            return false;

        Vector3 from = observer.GlobalPosition + Vector3.Up;
        Vector3 to = target.GlobalPosition + Vector3.Up;
        var query = PhysicsRayQueryParameters3D.Create(from, to);
        if (observer is CollisionObject3D collisionObject)
            query.Exclude = new Godot.Collections.Array<Rid> { collisionObject.GetRid() };

        Godot.Collections.Dictionary hit = observer.GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0 ||
            (hit.TryGetValue("collider", out Variant collider) && collider.AsGodotObject() == target);
    }

    private static void AssignNavigationTarget(Node3D member, Vector3 destination, string state)
    {
        member.SetMeta("SquadMoveTarget", destination);
        member.SetMeta("SquadState", state);
        NavigationAgent3D? navigation = member.GetNodeOrNull<NavigationAgent3D>("NavigationAgent3D");
        if (navigation is not null)
            navigation.TargetPosition = destination;
    }

    private static void SetPeek(Node3D member, bool peek, float lean)
    {
        member.SetMeta("SquadPeek", peek);
        member.SetMeta("SquadLean", lean);
        Node3D? pivot = member.GetNodeOrNull<Node3D>("CameraPivot");
        if (pivot is null)
            return;

        Vector3 rotation = pivot.Rotation;
        rotation.Z = lean;
        pivot.Rotation = rotation;
    }
}
