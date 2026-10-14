using System;
using Godot;
using ConquerOfDarkness;

namespace Sinerys.Combat;

public enum JineteCaptainArchetype
{
    Nightmare,
    Reaper,
    BreederBrunette,
    BreederBlonde,
    BreederRedhead
}

[GlobalClass]
public partial class JineteCaptainController : CharacterBody3D, IDamageReceiver
{
    private const string ShaderPath = "res://Shaders/Styles/aegis_cel_shade.gdshader";
    private const string OutlineShaderPath = "res://Shaders/Styles/cell_shade_outline.gdshader";
    private const string SpawnScenePath = "res://Scenes/Enemies/Enemy.tscn";
    private const float TargetRefreshSeconds = 0.25f;
    private const float GravityDefault = 9.8f;
    private const int MaximumBroodSize = 4;
    private const float NightmareStabilityDrain = 8.0f;

    [Export]
    public JineteCaptainArchetype Archetype { get; set; }

    [Export(PropertyHint.Layers3DPhysics)]
    public uint TargetCollisionMask { get; set; } = 1;

    [Signal]
    public delegate void HealthChangedEventHandler(float currentHealth, float maximumHealth);

    [Signal]
    public delegate void AttackTelegraphedEventHandler(string attackName, Node3D target, float windupSeconds);

    [Signal]
    public delegate void AttackResolvedEventHandler(string attackName, bool hit);

    [Signal]
    public delegate void MentalPressureAppliedEventHandler(Node3D target, float intensity);

    [Signal]
    public delegate void BroodSpawnedEventHandler(int count);

    [Signal]
    public delegate void DefeatedEventHandler();

    private Node3D? _target;
    private OmniLight3D? _telegraph;
    private Label3D? _nameplate;
    private ShaderMaterial? _bodyMaterial;
    private PackedScene? _spawnScene;
    private float _currentHealth;
    private float _gravity;
    private float _targetRefreshRemaining;
    private float _attackCooldownRemaining = 1.25f;
    private float _windupRemaining;
    private bool _defeated;

    public float MaxHealth => Archetype switch
    {
        JineteCaptainArchetype.Nightmare => 420.0f,
        JineteCaptainArchetype.Reaper => 680.0f,
        JineteCaptainArchetype.BreederBrunette or
        JineteCaptainArchetype.BreederBlonde or
        JineteCaptainArchetype.BreederRedhead => 560.0f,
        _ => throw new ArgumentOutOfRangeException(nameof(Archetype))
    };

    public float CurrentHealth => _currentHealth;
    public bool IsDefeated => _defeated;
    public bool IsBreeder => IsBreederArchetype(Archetype);
    public string DisplayName => Archetype switch
    {
        JineteCaptainArchetype.Nightmare => "NIGHTMARE // El Coro Ciego",
        JineteCaptainArchetype.Reaper => "THE REAPER // Segador de Hierro",
        JineteCaptainArchetype.BreederBrunette => "BREEDER // Brunete",
        JineteCaptainArchetype.BreederBlonde => "BREEDER // Rubia",
        JineteCaptainArchetype.BreederRedhead => "BREEDER // Pelirroja",
        _ => throw new ArgumentOutOfRangeException(nameof(Archetype))
    };

    public string AttackName => Archetype switch
    {
        JineteCaptainArchetype.Nightmare => "Coro de Estática",
        JineteCaptainArchetype.Reaper => "Arco de Guadaña",
        JineteCaptainArchetype.BreederBrunette or
        JineteCaptainArchetype.BreederBlonde or
        JineteCaptainArchetype.BreederRedhead => "Pulso de Crisálida",
        _ => throw new ArgumentOutOfRangeException(nameof(Archetype))
    };

    public override void _Ready()
    {
        if (!Enum.IsDefined(Archetype))
            throw new InvalidOperationException($"{nameof(JineteCaptainController)} has an unknown archetype.");
        if (TargetCollisionMask == 0)
            throw new InvalidOperationException($"{nameof(TargetCollisionMask)} must include at least one layer.");

        _currentHealth = MaxHealth;
        _gravity = (float)ProjectSettings.GetSetting(
            "physics/3d/default_gravity", GravityDefault).AsDouble();
        AddToGroup("Enemies");
        Name = DisplayName;
        BuildVisuals();
        _target = FindNearestTarget();

        if (IsBreeder)
        {
            _spawnScene = GD.Load<PackedScene>(SpawnScenePath)
                ?? throw new InvalidOperationException(
                    $"Breeder requires a PackedScene at '{SpawnScenePath}'.");
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_defeated || !double.IsFinite(delta) || delta <= 0.0 || delta > float.MaxValue)
            return;

        float dt = (float)delta;
        _targetRefreshRemaining -= dt;
        if (_targetRefreshRemaining <= 0.0f ||
            (_target is not null && !GodotObject.IsInstanceValid(_target)))
        {
            _target = FindNearestTarget();
            _targetRefreshRemaining = TargetRefreshSeconds;
        }

        Vector3 velocity = Velocity;
        if (!IsOnFloor())
            velocity.Y -= _gravity * dt;
        else if (velocity.Y < 0.0f)
            velocity.Y = 0.0f;

        _attackCooldownRemaining = Mathf.Max(0.0f, _attackCooldownRemaining - dt);
        if (_windupRemaining > 0.0f)
        {
            _windupRemaining -= dt;
            velocity.X = 0.0f;
            velocity.Z = 0.0f;
            if (_windupRemaining <= 0.0f)
                ResolveAttack();
        }
        else if (_target is not null)
        {
            Vector3 offset = _target.GlobalPosition - GlobalPosition;
            offset.Y = 0.0f;
            float distanceSquared = offset.LengthSquared();
            float range = AttackRange;
            if (distanceSquared <= range * range && _attackCooldownRemaining <= 0.0f)
            {
                BeginAttack();
                velocity.X = 0.0f;
                velocity.Z = 0.0f;
            }
            else if (distanceSquared > 0.0001f)
            {
                Vector3 direction = offset.Normalized();
                float movementSpeed = Archetype == JineteCaptainArchetype.Reaper ? 5.4f : 3.2f;
                velocity.X = direction.X * movementSpeed;
                velocity.Z = direction.Z * movementSpeed;
                LookAt(GlobalPosition + direction, Vector3.Up);
            }
        }

        Velocity = velocity;
        MoveAndSlide();
    }

    public void ApplyDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
        if (_defeated || amount == 0.0f)
            return;

        _currentHealth = Mathf.Max(0.0f, _currentHealth - amount);
        EmitSignal(SignalName.HealthChanged, _currentHealth, MaxHealth);
        if (_currentHealth <= 0.0f)
        {
            _defeated = true;
            Velocity = Vector3.Zero;
            EmitSignal(SignalName.Defeated);
            QueueFree();
        }
    }

    public void TakeDamage(float amount) => ApplyDamage(amount);

    private float AttackRange => Archetype switch
    {
        JineteCaptainArchetype.Nightmare => 11.0f,
        JineteCaptainArchetype.Reaper => 4.0f,
        _ => 7.5f
    };

    private void BeginAttack()
    {
        if (_target is null || !GodotObject.IsInstanceValid(_target))
            return;

        float windup = Archetype == JineteCaptainArchetype.Reaper ? 0.62f : 0.9f;
        _windupRemaining = windup;
        _attackCooldownRemaining = Archetype == JineteCaptainArchetype.Reaper ? 2.6f : 3.4f;
        if (_telegraph is not null)
        {
            _telegraph.LightColor = Archetype switch
            {
                JineteCaptainArchetype.Nightmare => new Color(0.76f, 0.08f, 0.52f),
                JineteCaptainArchetype.Reaper => new Color(0.95f, 0.035f, 0.08f),
                _ => new Color(0.94f, 0.16f, 0.22f)
            };
            _telegraph.Visible = true;
        }

        EmitSignal(SignalName.AttackTelegraphed, AttackName, _target, windup);
    }

    private void ResolveAttack()
    {
        if (_telegraph is not null)
            _telegraph.Visible = false;

        bool hit = false;
        if (_target is not null && GodotObject.IsInstanceValid(_target))
        {
            float radius = Archetype switch
            {
                JineteCaptainArchetype.Nightmare => 10.0f,
                JineteCaptainArchetype.Reaper => 4.8f,
                _ => 7.5f
            };
            if (GlobalPosition.DistanceSquaredTo(_target.GlobalPosition) <= radius * radius)
            {
                IDamageReceiver? receiver = FindDamageReceiver(_target);
                if (receiver is not null)
                {
                    receiver.ApplyDamage(AttackDamage);
                    hit = true;
                    if (Archetype == JineteCaptainArchetype.Nightmare)
                    {
                        if (_target is ConquerOfDarkness.PlayerController player)
                            player.DrainMentalStability(NightmareStabilityDrain);
                        EmitSignal(SignalName.MentalPressureApplied, _target, 0.35f);
                    }
                }
            }
        }

        if (IsBreeder)
            SpawnBrood();

        EmitSignal(SignalName.AttackResolved, AttackName, hit);
    }

    private float AttackDamage => Archetype switch
    {
        JineteCaptainArchetype.Nightmare => 13.0f,
        JineteCaptainArchetype.Reaper => 28.0f,
        _ => 17.0f
    };

    internal int SpawnBrood()
    {
        if (!IsBreeder)
            throw new InvalidOperationException("Only a Breeder captain can spawn brood.");
        if (_spawnScene is null)
            throw new InvalidOperationException("Breeder spawn scene was not initialized.");
        Node parent = GetParent()
            ?? throw new InvalidOperationException("Breeder must have a parent to spawn brood.");

        int activeSpawnCount = 0;
        foreach (Node node in GetTree().GetNodesInGroup("JineteSpawnlings"))
        {
            if (GodotObject.IsInstanceValid(node))
                activeSpawnCount++;
        }

        int count = Mathf.Max(0, Mathf.Min(2, MaximumBroodSize - activeSpawnCount));
        for (int index = 0; index < count; index++)
        {
            EnemyController spawnling = _spawnScene.Instantiate<EnemyController>();
            spawnling.Name = $"{Archetype}_Spawnling_{index + 1}";
            spawnling.MaxHealth = 36.0f;
            spawnling.AttackDamage = 6.0f;
            spawnling.MoveSpeed = 3.6f;
            parent.AddChild(spawnling);
            float side = index == 0 ? -1.0f : 1.0f;
            spawnling.GlobalPosition = GlobalPosition + new Vector3(side * 1.5f, 0.0f, 1.8f);
            spawnling.AddToGroup("JineteSpawnlings");
        }

        if (count > 0)
            EmitSignal(SignalName.BroodSpawned, count);
        return count;
    }

    private Node3D? FindNearestTarget()
    {
        Node3D? nearest = FindNearestInGroup("Player");
        return nearest ?? FindNearestInGroup("Aegis");
    }

    private Node3D? FindNearestInGroup(StringName group)
    {
        Node3D? nearest = null;
        float nearestDistanceSquared = float.PositiveInfinity;
        foreach (Node node in GetTree().GetNodesInGroup(group))
        {
            if (node is not Node3D candidate || candidate == this ||
                !GodotObject.IsInstanceValid(candidate))
            {
                continue;
            }
            if (candidate is CollisionObject3D collisionObject &&
                (collisionObject.CollisionLayer & TargetCollisionMask) == 0)
                continue;

            float distanceSquared = GlobalPosition.DistanceSquaredTo(candidate.GlobalPosition);
            if (distanceSquared < nearestDistanceSquared)
            {
                nearest = candidate;
                nearestDistanceSquared = distanceSquared;
            }
        }

        return nearest;
    }

    private static IDamageReceiver? FindDamageReceiver(Node target)
    {
        Node? current = target;
        while (current is not null)
        {
            if (current is IDamageReceiver receiver)
                return receiver;
            current = current.GetParent();
        }

        return null;
    }

    private void BuildVisuals()
    {
        Shader shader = GD.Load<Shader>(ShaderPath)
            ?? throw new InvalidOperationException($"Cel shader was not found at '{ShaderPath}'.");
        Shader outlineShader = GD.Load<Shader>(OutlineShaderPath)
            ?? throw new InvalidOperationException($"Outline shader was not found at '{OutlineShaderPath}'.");
        Color bodyColor = GetBodyColor();
        var outline = new ShaderMaterial { Shader = outlineShader };
        outline.SetShaderParameter("outline_color", new Color(0.012f, 0.004f, 0.02f, 1.0f));
        outline.SetShaderParameter("outline_width", 0.028f);
        _bodyMaterial = new ShaderMaterial { Shader = shader, NextPass = outline };
        _bodyMaterial.SetShaderParameter("albedo_color", bodyColor);
        _bodyMaterial.SetShaderParameter("toon_threshold", 0.42f);
        _bodyMaterial.SetShaderParameter("toon_softness", 0.008f);
        _bodyMaterial.SetShaderParameter("hatching_enabled", true);
        _bodyMaterial.SetShaderParameter("hatch_strength", 0.36f);

        AddMesh("Armor", new CapsuleMesh { Radius = 0.58f, Height = 2.25f },
            new Vector3(0.0f, 1.15f, 0.0f), Vector3.One, _bodyMaterial);

        if (Archetype == JineteCaptainArchetype.Nightmare)
            BuildNightmareSilhouette();
        else if (Archetype == JineteCaptainArchetype.Reaper)
            BuildReaperSilhouette();
        else
            BuildBreederSilhouette();

        var label = new Label3D
        {
            Name = "Nameplate",
            Text = DisplayName,
            Position = new Vector3(0.0f, 2.9f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 32,
            Modulate = new Color(0.92f, 0.82f, 0.85f)
        };
        AddChild(label);
        _nameplate = label;

        var light = new OmniLight3D
        {
            Name = "AttackTelegraph",
            Position = new Vector3(0.0f, 1.1f, 0.0f),
            LightColor = new Color(0.9f, 0.02f, 0.22f),
            LightEnergy = 1.3f,
            OmniRange = 6.0f,
            Visible = false
        };
        AddChild(light);
        _telegraph = light;
    }

    private void BuildNightmareSilhouette()
    {
        Color thornColor = new(0.22f, 0.055f, 0.18f);
        for (int index = 0; index < 6; index++)
        {
            float side = index % 2 == 0 ? -1.0f : 1.0f;
            float height = 0.42f + index * 0.17f;
            var spike = new BoxMesh { Size = new Vector3(0.18f, 0.74f, 0.2f) };
            AddMesh($"BlindThorn{index}", spike,
                new Vector3(side * (0.5f + index * 0.035f), height, -0.04f),
                new Vector3(1.0f, 1.0f + index * 0.08f, 1.0f),
                CreateMaterial(thornColor));
        }
    }

    private void BuildReaperSilhouette()
    {
        var shaft = new CylinderMesh { TopRadius = 0.045f, BottomRadius = 0.065f, Height = 2.4f };
        AddMesh("ScytheShaft", shaft, new Vector3(0.92f, 1.65f, -0.08f),
            Vector3.One, CreateMaterial(new Color(0.38f, 0.42f, 0.48f)));
        var blade = new BoxMesh { Size = new Vector3(0.17f, 1.25f, 0.42f) };
        AddMesh("ScytheBlade", blade, new Vector3(1.18f, 2.55f, -0.08f),
            new Vector3(1.0f, 1.0f, 1.0f), CreateMaterial(new Color(0.72f, 0.74f, 0.77f)),
            new Vector3(0.0f, 0.0f, -0.68f));
    }

    private void BuildBreederSilhouette()
    {
        var shell = new SphereMesh { Radius = 0.83f, Height = 1.3f };
        AddMesh("Chrysalis", shell, new Vector3(0.0f, 0.48f, 0.05f),
            new Vector3(1.0f, 0.9f, 0.9f), CreateMaterial(GetShellColor()));
        Color accent = GetBodyColor().Lightened(0.16f);
        for (int index = 0; index < 3; index++)
        {
            float angle = index * Mathf.Tau / 3.0f;
            Vector3 position = new(Mathf.Cos(angle) * 0.53f, 0.24f, Mathf.Sin(angle) * 0.53f);
            AddMesh($"ChrysalisSpine{index}",
                new BoxMesh { Size = new Vector3(0.15f, 0.72f, 0.16f) },
                position, Vector3.One, CreateMaterial(accent),
                new Vector3(0.0f, angle, -0.34f));
        }
    }

    private void AddMesh(
        string meshName,
        Mesh mesh,
        Vector3 position,
        Vector3 scale,
        ShaderMaterial material,
        Vector3? rotation = null)
    {
        var instance = new MeshInstance3D
        {
            Name = meshName,
            Mesh = mesh,
            Position = position,
            Scale = scale,
            MaterialOverride = material
        };
        if (rotation is { } angles)
            instance.Rotation = angles;
        AddChild(instance);
    }

    private ShaderMaterial CreateMaterial(Color color)
    {
        ShaderMaterial baseMaterial = _bodyMaterial
            ?? throw new InvalidOperationException("Captain visual material was not initialized.");
        var material = (ShaderMaterial)baseMaterial.Duplicate();
        material.SetShaderParameter("albedo_color", color);
        return material;
    }

    private Color GetBodyColor() => Archetype switch
    {
        JineteCaptainArchetype.Nightmare => new Color(0.21f, 0.13f, 0.25f),
        JineteCaptainArchetype.Reaper => new Color(0.36f, 0.39f, 0.44f),
        JineteCaptainArchetype.BreederBrunette => new Color(0.48f, 0.19f, 0.13f),
        JineteCaptainArchetype.BreederBlonde => new Color(0.58f, 0.43f, 0.21f),
        JineteCaptainArchetype.BreederRedhead => new Color(0.58f, 0.14f, 0.12f),
        _ => throw new ArgumentOutOfRangeException(nameof(Archetype))
    };

    private Color GetShellColor() => Archetype switch
    {
        JineteCaptainArchetype.BreederBrunette => new Color(0.18f, 0.07f, 0.065f),
        JineteCaptainArchetype.BreederBlonde => new Color(0.24f, 0.17f, 0.08f),
        JineteCaptainArchetype.BreederRedhead => new Color(0.23f, 0.045f, 0.055f),
        _ => GetBodyColor().Darkened(0.45f)
    };

    private static bool IsBreederArchetype(JineteCaptainArchetype archetype) =>
        archetype is JineteCaptainArchetype.BreederBrunette or
            JineteCaptainArchetype.BreederBlonde or JineteCaptainArchetype.BreederRedhead;
}
