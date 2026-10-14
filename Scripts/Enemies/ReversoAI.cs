using System;
using System.Collections.Generic;
using Godot;

namespace Sinerys.Combat;

public enum ReversoAttack
{
    CrimsonNeedle,
    EchoBite,
    PointZeroCollapse
}

[GlobalClass]
public partial class ReversoAI : CharacterBody3D, ConquerOfDarkness.IDamageReceiver
{
    public const string DisplayName = "EL REVERSO // LA AGUJA ROTA";
    private const float DefaultMaxHealth = 1200.0f;
    public const string CrimsonNeedleName = "Aguja Carmesí";
    public const string EchoBiteName = "Mordida del Eco";
    public const string PointZeroCollapseName = "Colapso de Punto Cero";

    private static readonly string[] Quotes =
    {
        "¡El CERN rompió la aguja y el tiempo sangra!",
        "No hay refugio en el 2051... solo el Punto Cero los liberará.",
        "El S.Y.N.A.P.S.E. es solo una jaula de titanio para su miedo."
    };

    private const string GravitySetting = "physics/3d/default_gravity";
    private const float TargetRefreshSeconds = 0.25f;

    [Signal]
    public delegate void QuoteSpokenEventHandler(string quote);

    [Signal]
    public delegate void PointZeroCollapseStartedEventHandler();

    [Signal]
    public delegate void AttackTelegraphedEventHandler(
        string attackName,
        Node3D target,
        float windupSeconds);

    [Signal]
    public delegate void AttackResolvedEventHandler(string attackName, bool hit);

    [Signal]
    public delegate void HealthChangedEventHandler(float currentHealth, float maximumHealth);

    [Signal]
    public delegate void DefeatedEventHandler();

    [Export(PropertyHint.Range, "1,5000,1")]
    public float MaxHealth { get; private set; } = DefaultMaxHealth;

    public float CurrentHealth { get; private set; } = DefaultMaxHealth;
    public bool IsDefeated { get; private set; }

    [Export(PropertyHint.Range, "0,100,1")]
    public float PointZeroCharge { get; private set; }

    [Export(PropertyHint.Range, "0.1,30,0.1")]
    public float MoveSpeed { get; private set; } = 4.2f;

    [Export(PropertyHint.Range, "1,40,0.5")]
    public float AttackRange { get; private set; } = 16.0f;

    [Export(PropertyHint.Range, "0.5,5,0.1")]
    public float MeleeRange { get; private set; } = 2.6f;

    [Export(PropertyHint.Range, "0.1,200,0.1")]
    public float CrimsonNeedleDamage { get; private set; } = 18.0f;

    [Export(PropertyHint.Range, "0.1,200,0.1")]
    public float EchoBiteDamage { get; private set; } = 30.0f;

    [Export(PropertyHint.Range, "0.1,200,0.1")]
    public float PointZeroDamage { get; private set; } = 48.0f;

    [Export(PropertyHint.Range, "1,30,0.5")]
    public float PointZeroRadius { get; private set; } = 7.5f;

    [Export(PropertyHint.Range, "0.1,15,0.1")]
    public float AttackCooldownSeconds { get; private set; } = 2.8f;

    [Export(PropertyHint.Range, "0.1,5,0.05")]
    public float AttackWindupSeconds { get; private set; } = 0.8f;

    [Export(PropertyHint.Layers3DPhysics)]
    public uint TargetCollisionMask { get; private set; } = 1;

    [Export]
    public NodePath TelegraphLightPath { get; set; } = new("VisualRoot/AttackTelegraph");

    [Export]
    public NodePath NameplatePath { get; set; } = new("Nameplate");

    public bool CollapseTriggered { get; private set; }
    public bool CollapseResolved { get; private set; }
    public ReversoAttack? ActiveAttack { get; private set; }
    public string ActiveAttackName => ActiveAttack is { } attack ? GetAttackName(attack) : string.Empty;

    private Node3D? _target;
    private OmniLight3D? _telegraphLight;
    private Label3D? _nameplate;
    private float _gravity;
    private float _targetRefreshTimer;
    private float _attackCooldownRemaining;
    private float _windupRemaining;
    private float _windupDuration;
    private float _elapsedSeconds;

    public override void _Ready()
    {
        ValidateConfiguration();
        PointZeroCharge = Mathf.Clamp(PointZeroCharge, 0.0f, 100.0f);
        if (!float.IsFinite(MaxHealth) || MaxHealth <= 0.0f)
            throw new InvalidOperationException($"{nameof(MaxHealth)} must be finite and positive.");
        CurrentHealth = MaxHealth;
        _gravity = (float)ProjectSettings.GetSetting(GravitySetting, 9.8f).AsDouble();
        _telegraphLight = GetNodeOrNull<OmniLight3D>(TelegraphLightPath);
        if (_telegraphLight is null && TelegraphLightPath != new NodePath(""))
            GD.PushWarning($"{nameof(ReversoAI)} has no attack telegraph light at '{TelegraphLightPath}'.");
        else
            _telegraphLight?.SetDeferred("visible", false);
        _nameplate = GetNodeOrNull<Label3D>(NameplatePath);
        if (_nameplate is null && NameplatePath != new NodePath(""))
            GD.PushWarning($"{nameof(ReversoAI)} has no nameplate at '{NameplatePath}'.");

        AddToGroup("Enemies");
        _target = FindTarget();
    }

    public void ApplyDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
        if (IsDefeated || amount == 0.0f)
            return;

        CurrentHealth = Mathf.Max(0.0f, CurrentHealth - amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
        if (CurrentHealth <= 0.0f)
        {
            IsDefeated = true;
            EmitSignal(SignalName.Defeated);
            QueueFree();
        }
    }

    public void TakeDamage(float amount) => ApplyDamage(amount);

    public override void _PhysicsProcess(double delta)
    {
        if (IsDefeated || !double.IsFinite(delta) || delta <= 0.0)
            return;

        float dt = (float)delta;
        _elapsedSeconds += dt;
        _targetRefreshTimer -= dt;
        _attackCooldownRemaining = Mathf.Max(0.0f, _attackCooldownRemaining - dt);
        if (_targetRefreshTimer <= 0.0f ||
            _target is null ||
            !GodotObject.IsInstanceValid(_target))
        {
            _target = FindTarget();
            _targetRefreshTimer = TargetRefreshSeconds;
        }

        Vector3 velocity = Velocity;
        if (!IsOnFloor())
            velocity.Y -= _gravity * dt;
        else if (velocity.Y < 0.0f)
            velocity.Y = 0.0f;

        if (ActiveAttack is { } activeAttack)
        {
            velocity.X = 0.0f;
            velocity.Z = 0.0f;
            _windupRemaining -= dt;
            UpdateTelegraph(activeAttack);
            if (_windupRemaining <= 0.0f)
                ResolveAttack(activeAttack);
        }
        else if (CollapseTriggered && !CollapseResolved)
        {
            velocity.X = 0.0f;
            velocity.Z = 0.0f;
            BeginAttack(ReversoAttack.PointZeroCollapse);
        }
        else if (_target is { } target && GodotObject.IsInstanceValid(target))
        {
            Vector3 offset = target.GlobalPosition - GlobalPosition;
            offset.Y = 0.0f;
            float distanceSquared = offset.LengthSquared();
            if (distanceSquared > Mathf.Epsilon)
            {
                Vector3 direction = offset / Mathf.Sqrt(distanceSquared);
                LookAt(GlobalPosition + direction, Vector3.Up);

                if (_attackCooldownRemaining <= 0.0f &&
                    distanceSquared <= AttackRange * AttackRange)
                {
                    BeginAttack(distanceSquared <= MeleeRange * MeleeRange
                        ? ReversoAttack.EchoBite
                        : ReversoAttack.CrimsonNeedle);
                    velocity.X = 0.0f;
                    velocity.Z = 0.0f;
                }
                else if (distanceSquared > AttackRange * AttackRange)
                {
                    velocity.X = direction.X * MoveSpeed;
                    velocity.Z = direction.Z * MoveSpeed;
                }
                else
                {
                    velocity.X = 0.0f;
                    velocity.Z = 0.0f;
                }
            }
        }
        else
        {
            velocity.X = Mathf.MoveToward(velocity.X, 0.0f, MoveSpeed * dt);
            velocity.Z = Mathf.MoveToward(velocity.Z, 0.0f, MoveSpeed * dt);
        }

        Velocity = velocity;
        MoveAndSlide();
    }

    public string SpeakRandom()
    {
        string quote = Quotes[Random.Shared.Next(Quotes.Length)];
        EmitSignal(SignalName.QuoteSpoken, quote);
        return quote;
    }

    public void AdvancePointZero(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Charge must be finite and non-negative.");
        if (CollapseTriggered || amount == 0.0f)
            return;

        PointZeroCharge = Mathf.Min(100.0f, PointZeroCharge + amount);
        if (PointZeroCharge >= 100.0f)
        {
            CollapseTriggered = true;
            EmitSignal(SignalName.PointZeroCollapseStarted);
            GD.Print($"[{DisplayName}] INICIANDO {PointZeroCollapseName.ToUpperInvariant()}");
        }
    }

    public static string GetAttackName(ReversoAttack attack) => attack switch
    {
        ReversoAttack.CrimsonNeedle => CrimsonNeedleName,
        ReversoAttack.EchoBite => EchoBiteName,
        ReversoAttack.PointZeroCollapse => PointZeroCollapseName,
        _ => throw new ArgumentOutOfRangeException(nameof(attack), attack, "Unknown Reverso attack.")
    };

    private void BeginAttack(ReversoAttack attack)
    {
        ActiveAttack = attack;
        _windupDuration = attack == ReversoAttack.PointZeroCollapse
            ? AttackWindupSeconds * 1.5f
            : AttackWindupSeconds;
        _windupRemaining = _windupDuration;
        if (_telegraphLight is not null)
            _telegraphLight.Visible = true;
        if (_nameplate is not null)
        {
            _nameplate.Text = $"{DisplayName}\n{GetAttackName(attack).ToUpperInvariant()}";
            _nameplate.Modulate = new Color(1.0f, 0.08f, 0.2f);
        }

        Node3D target = _target is { } liveTarget && GodotObject.IsInstanceValid(liveTarget)
            ? liveTarget
            : this;
        EmitSignal(SignalName.AttackTelegraphed, GetAttackName(attack), target, _windupDuration);
    }

    private void UpdateTelegraph(ReversoAttack attack)
    {
        if (_telegraphLight is null)
            return;

        float pulse = 1.0f + Mathf.Sin(_elapsedSeconds * 18.0f) * 0.3f;
        float attackMultiplier = attack == ReversoAttack.PointZeroCollapse ? 2.2f : 1.0f;
        _telegraphLight.LightEnergy = pulse * attackMultiplier;
    }

    private void ResolveAttack(ReversoAttack attack)
    {
        bool hit = attack switch
        {
            ReversoAttack.CrimsonNeedle => ResolveCrimsonNeedle(),
            ReversoAttack.EchoBite => ResolveEchoBite(),
            ReversoAttack.PointZeroCollapse => ResolvePointZeroCollapse(),
            _ => throw new ArgumentOutOfRangeException(nameof(attack), attack, "Unknown Reverso attack.")
        };

        if (attack == ReversoAttack.PointZeroCollapse)
            CollapseResolved = true;
        ActiveAttack = null;
        _windupRemaining = 0.0f;
        _attackCooldownRemaining = AttackCooldownSeconds;
        if (_telegraphLight is not null)
            _telegraphLight.Visible = false;
        if (_nameplate is { } nameplate && GodotObject.IsInstanceValid(nameplate))
        {
            SceneTreeTimer timer = GetTree().CreateTimer(0.8);
            timer.Timeout += () =>
            {
                if (GodotObject.IsInstanceValid(nameplate))
                {
                    nameplate.Text = DisplayName;
                    nameplate.Modulate = new Color(0.96f, 0.24f, 0.38f);
                }
            };
        }

        EmitSignal(SignalName.AttackResolved, GetAttackName(attack), hit);
    }

    private bool ResolveCrimsonNeedle()
    {
        if (_target is not { } target || !GodotObject.IsInstanceValid(target))
            return false;

        Vector3 origin = GlobalPosition + Vector3.Up * 1.3f;
        Vector3 destination = target.GlobalPosition + Vector3.Up;
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(
            origin,
            destination,
            TargetCollisionMask);
        query.Exclude = new Godot.Collections.Array<Rid> { GetRid() };

        Godot.Collections.Dictionary result = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (!result.TryGetValue("collider", out Variant collider) ||
            collider.AsGodotObject() is not Node hitNode ||
            FindDamageReceiver(hitNode) is not { } receiver)
        {
            return false;
        }

        receiver.ApplyDamage(CrimsonNeedleDamage);
        DrawCrimsonNeedle(origin, destination);
        return true;
    }

    private bool ResolveEchoBite()
    {
        if (_target is not { } target || !GodotObject.IsInstanceValid(target) ||
            GlobalPosition.DistanceSquaredTo(target.GlobalPosition) > MeleeRange * MeleeRange ||
            FindDamageReceiver(target) is not { } receiver)
        {
            return false;
        }

        receiver.ApplyDamage(EchoBiteDamage);
        return true;
    }

    private bool ResolvePointZeroCollapse()
    {
        bool hit = false;
        HashSet<ulong> damagedTargets = new();
        foreach (string group in new[] { "Player", "Aegis" })
        {
            foreach (Node node in GetTree().GetNodesInGroup(group))
            {
                if (node is not Node3D target || target == this ||
                    !GodotObject.IsInstanceValid(target) ||
                    GlobalPosition.DistanceSquaredTo(target.GlobalPosition) > PointZeroRadius * PointZeroRadius ||
                    !damagedTargets.Add(target.GetInstanceId()) ||
                    FindDamageReceiver(target) is not { } receiver)
                {
                    continue;
                }

                receiver.ApplyDamage(PointZeroDamage);
                hit = true;
            }
        }

        return hit;
    }

    private void DrawCrimsonNeedle(Vector3 origin, Vector3 destination)
    {
        Node3D parent = GetParent() as Node3D
            ?? throw new InvalidOperationException(
                "Reverso must have a Node3D parent to render its attack.");
        ImmediateMesh mesh = new();
        mesh.SurfaceBegin(Mesh.PrimitiveType.Lines);
        mesh.SurfaceAddVertex(parent.ToLocal(origin));
        mesh.SurfaceAddVertex(parent.ToLocal(destination));
        mesh.SurfaceEnd();

        StandardMaterial3D material = new()
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            AlbedoColor = new Color(1.0f, 0.015f, 0.18f),
            EmissionEnabled = true,
            Emission = new Color(1.0f, 0.0f, 0.16f),
            EmissionEnergyMultiplier = 4.0f
        };
        MeshInstance3D beam = new()
        {
            Name = "CrimsonNeedleFlash",
            Mesh = mesh,
            MaterialOverride = material
        };
        parent.AddChild(beam);
        GetTree().CreateTimer(0.12).Timeout += beam.QueueFree;
    }

    private Node3D? FindTarget()
    {
        Node3D? nearest = null;
        float nearestDistanceSquared = float.PositiveInfinity;
        foreach (string group in new[] { "Player", "Aegis" })
        {
            foreach (Node node in GetTree().GetNodesInGroup(group))
            {
                if (node is not Node3D candidate || candidate == this ||
                    !GodotObject.IsInstanceValid(candidate) ||
                    FindDamageReceiver(candidate) is null)
                {
                    continue;
                }

                float distanceSquared = GlobalPosition.DistanceSquaredTo(candidate.GlobalPosition);
                if (distanceSquared < nearestDistanceSquared)
                {
                    nearest = candidate;
                    nearestDistanceSquared = distanceSquared;
                }
            }
        }

        return nearest;
    }

    private static ConquerOfDarkness.IDamageReceiver? FindDamageReceiver(Node node)
    {
        Node? current = node;
        while (current is not null)
        {
            if (current is ConquerOfDarkness.IDamageReceiver receiver)
                return receiver;
            current = current.GetParent();
        }

        return null;
    }

    private void ValidateConfiguration()
    {
        if (!float.IsFinite(PointZeroCharge) ||
            !float.IsFinite(MoveSpeed) || MoveSpeed <= 0.0f ||
            !float.IsFinite(AttackRange) || AttackRange <= 0.0f ||
            !float.IsFinite(MeleeRange) || MeleeRange <= 0.0f ||
            MeleeRange >= AttackRange ||
            !float.IsFinite(CrimsonNeedleDamage) || CrimsonNeedleDamage < 0.0f ||
            !float.IsFinite(EchoBiteDamage) || EchoBiteDamage < 0.0f ||
            !float.IsFinite(PointZeroDamage) || PointZeroDamage < 0.0f ||
            !float.IsFinite(PointZeroRadius) || PointZeroRadius <= 0.0f ||
            !float.IsFinite(AttackCooldownSeconds) || AttackCooldownSeconds <= 0.0f ||
            !float.IsFinite(AttackWindupSeconds) || AttackWindupSeconds <= 0.0f ||
            TargetCollisionMask == 0)
        {
            throw new InvalidOperationException("Reverso combat configuration contains invalid values.");
        }
    }
}
