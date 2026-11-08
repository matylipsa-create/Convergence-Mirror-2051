using System;
using Godot;
using ConquerOfDarkness;
using ConquerOfDarkness.Core;
using Convergence.Core;
using Sinerys.Vision.Core;

namespace ConquerOfDarkness.Bosses;

[GlobalClass]
public partial class OmniosFinalBossController : CharacterBody3D, IDamageReceiver
{
    public enum Act
    {
        One = 1,
        Two = 2,
        Three = 3,
        Four = 4
    }

    private const string CelShaderPath = "res://Shaders/Styles/aegis_cel_shade.gdshader";
    private const string OutlineShaderPath = "res://Shaders/Styles/cell_shade_outline.gdshader";

    [Export(PropertyHint.Range, "100,100000,100")]
    public float MaxHealth { get; private set; } = 20000.0f;

    [Export]
    public Act StartingAct { get; private set; } = Act.One;

    [Export(PropertyHint.Range, "1,100,0.5")]
    public float AttackCooldownSeconds { get; private set; } = 4.5f;

    [Export(PropertyHint.Range, "0.1,5,0.05")]
    public float AttackWindupSeconds { get; private set; } = 1.25f;

    public Act CurrentAct { get; private set; } = Act.One;
    public float CurrentHealth { get; private set; }
    public bool IsDefeated { get; private set; }
    public float HealthPercentage => MaxHealth > 0.0f ? CurrentHealth / MaxHealth : 0.0f;
    public string CurrentAttackName => GetAttackName(CurrentAct);

    public event Action<Act>? ActChanged;

    [Signal]
    public delegate void HealthChangedEventHandler(float currentHealth, float maximumHealth);

    [Signal]
    public delegate void ActTransitionedEventHandler(int previousAct, int currentAct, string attackName);

    [Signal]
    public delegate void AttackTelegraphedEventHandler(string attackName, float windupSeconds, float radius);

    [Signal]
    public delegate void AttackResolvedEventHandler(string attackName, int targetsHit);

    [Signal]
    public delegate void TemporalDistortionRequestedEventHandler(int act, float intensity, float durationSeconds);

    [Signal]
    public delegate void DefeatedEventHandler();

    private static readonly string[] ActNames = { "One", "Two", "Three", "Four" };
    private ShaderMaterial? _coreMaterial;
    private OmniLight3D? _telegraphLight;
    private float _attackCooldownRemaining;
    private float _windupRemaining;
    private Act _pendingAttackAct;

    public override void _Ready()
    {
        if (!float.IsFinite(MaxHealth) || MaxHealth <= 0.0f ||
            !Enum.IsDefined(StartingAct) ||
            !float.IsFinite(AttackCooldownSeconds) || AttackCooldownSeconds <= 0.0f ||
            !float.IsFinite(AttackWindupSeconds) || AttackWindupSeconds <= 0.0f)
        {
            throw new InvalidOperationException("Omnios configuration must contain finite positive values.");
        }

        CurrentHealth = MaxHealth;
        CurrentAct = StartingAct;
        _attackCooldownRemaining = 2.5f;
        AddToGroup("Enemies");
        BuildVisuals();
        UpdateActVisuals();
        EmitStat("OmniosHealth", CurrentHealth);
        ActChanged?.Invoke(CurrentAct);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (IsDefeated || !double.IsFinite(delta) || delta <= 0.0 || delta > float.MaxValue)
            return;

        float dt = (float)delta;
        if (_windupRemaining > 0.0f)
        {
            _windupRemaining -= dt;
            if (_telegraphLight is not null)
                _telegraphLight.LightEnergy = 0.6f + Mathf.Abs(Mathf.Sin(_windupRemaining * 13.0f)) * 2.1f;
            if (_windupRemaining <= 0.0f)
                ResolveAttack();
            return;
        }

        _attackCooldownRemaining = Mathf.Max(0.0f, _attackCooldownRemaining - dt);
        if (_attackCooldownRemaining > 0.0f)
            return;

        BeginAttack();
    }

    public void ApplyDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
        if (IsDefeated || amount == 0.0f)
            return;

        CurrentHealth = Mathf.Max(0.0f, CurrentHealth - amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
        EmitStat("OmniosHealth", CurrentHealth);
        AdvanceActsForCurrentHealth();
        if (CurrentHealth <= 0.0f)
        {
            IsDefeated = true;
            if (_telegraphLight is not null)
                _telegraphLight.Visible = false;
            EmitSignal(SignalName.Defeated);
            EmitGambit("OmniosDefeated");
            AwardDefeatRewardAsync();
        }
    }

    public void TakeDamage(float amount) => ApplyDamage(amount);

    private async void AwardDefeatRewardAsync() =>
        await LootRewardManager.Instance.OnBossDefeated("Omnios", 2000);

    public bool AdvanceAct()
    {
        if (CurrentAct == Act.Four || IsDefeated)
            return false;

        Act previousAct = CurrentAct;
        CurrentAct = (Act)((int)CurrentAct + 1);
        UpdateActVisuals();
        ActChanged?.Invoke(CurrentAct);
        EmitSignal(
            SignalName.ActTransitioned,
            (int)previousAct,
            (int)CurrentAct,
            GetAttackName(CurrentAct));
        EmitGambit($"OmniosAct{ActNames[(int)CurrentAct - 1]}");
        if (CurrentAct == Act.Three)
            EmitSignal(SignalName.TemporalDistortionRequested, (int)CurrentAct, 0.35f, 2.0f);
        if (CurrentAct == Act.Four)
        {
            EmitSignal(SignalName.TemporalDistortionRequested, (int)CurrentAct, 0.7f, 3.5f);
            EmitGambit("OmniosInsideTheCore");
        }
        return true;
    }

    private void AdvanceActsForCurrentHealth()
    {
        while ((int)CurrentAct < (int)Act.Four)
        {
            float threshold = CurrentAct switch
            {
                Act.One => 0.75f,
                Act.Two => 0.50f,
                Act.Three => 0.25f,
                _ => 0.0f
            };

            if (HealthPercentage > threshold)
                break;
            AdvanceAct();
        }
    }

    private void BeginAttack()
    {
        _pendingAttackAct = CurrentAct;
        float radius = GetEffectiveAttackRadius(_pendingAttackAct);
        _windupRemaining = AttackWindupSeconds;
        _attackCooldownRemaining = Mathf.Max(
            0.65f,
            AttackCooldownSeconds - ((int)_pendingAttackAct - 1) * 0.7f);
        if (_telegraphLight is not null)
        {
            _telegraphLight.Visible = true;
            _telegraphLight.LightEnergy = 1.2f;
            _telegraphLight.OmniRange = radius;
        }

        EmitSignal(
            SignalName.AttackTelegraphed,
            GetAttackName(_pendingAttackAct),
            AttackWindupSeconds,
            radius);
    }

    private void ResolveAttack()
    {
        if (_telegraphLight is not null)
            _telegraphLight.Visible = false;

        int targetsHit = 0;
        Godot.Collections.Array<Node> targets = GetTree().GetNodesInGroup("Player");
        if (targets.Count == 0)
            targets = GetTree().GetNodesInGroup("Aegis");

        float radius = GetEffectiveAttackRadius(_pendingAttackAct);
        float radiusSquared = radius * radius;
        float damage = GetAttackDamage(_pendingAttackAct) * GlobalManager.Instance.CoopDamageMultiplier;
        foreach (Node node in targets)
        {
            if (node is not Node3D target || !GodotObject.IsInstanceValid(target) ||
                GlobalPosition.DistanceSquaredTo(target.GlobalPosition) > radiusSquared)
            {
                continue;
            }

            IDamageReceiver? receiver = FindDamageReceiver(target);
            if (receiver is null)
                continue;
            receiver.ApplyDamage(damage);
            targetsHit++;
        }

        EmitSignal(SignalName.AttackResolved, GetAttackName(_pendingAttackAct), targetsHit);
    }

    private void BuildVisuals()
    {
        Shader shader = GD.Load<Shader>(CelShaderPath)
            ?? throw new InvalidOperationException($"Cel shader was not found at '{CelShaderPath}'.");
        Shader outlineShader = GD.Load<Shader>(OutlineShaderPath)
            ?? throw new InvalidOperationException($"Outline shader was not found at '{OutlineShaderPath}'.");
        var outline = new ShaderMaterial { Shader = outlineShader };
        outline.SetShaderParameter("outline_color", new Color(0.008f, 0.002f, 0.018f, 1.0f));
        outline.SetShaderParameter("outline_width", 0.032f);
        _coreMaterial = new ShaderMaterial { Shader = shader, NextPass = outline };
        _coreMaterial.SetShaderParameter("albedo_color", new Color(0.24f, 0.27f, 0.34f));
        _coreMaterial.SetShaderParameter("toon_threshold", 0.42f);
        _coreMaterial.SetShaderParameter("toon_softness", 0.008f);
        _coreMaterial.SetShaderParameter("hatching_enabled", true);
        _coreMaterial.SetShaderParameter("hatch_strength", 0.42f);

        AddVisual("OmniosBody", new CapsuleMesh { Radius = 1.0f, Height = 3.3f },
            new Vector3(0.0f, 1.65f, 0.0f), Vector3.One);
        AddVisual("CoreOne", new SphereMesh { Radius = 0.48f, Height = 0.96f },
            new Vector3(0.0f, 1.82f, -0.82f), Vector3.One);

        for (int index = 0; index < 4; index++)
        {
            float angle = index * Mathf.Tau / 4.0f;
            var shard = new BoxMesh { Size = new Vector3(0.3f, 1.15f, 0.38f) };
            AddVisual($"ParadoxShard{index}",
                shard,
                new Vector3(Mathf.Cos(angle) * 1.25f, 1.7f + (index % 2) * 0.45f, Mathf.Sin(angle) * 1.25f),
                Vector3.One,
                new Vector3(0.0f, angle, -0.22f));
        }

        var label = new Label3D
        {
            Name = "Nameplate",
            Text = "OMNIOS // ARQUITECTO DEL COLAPSO",
            Position = new Vector3(0.0f, 3.8f, 0.0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 32,
            Modulate = new Color(0.88f, 0.82f, 0.92f)
        };
        AddChild(label);
        var light = new OmniLight3D
        {
            Name = "AttackTelegraph",
            Position = new Vector3(0.0f, 1.4f, 0.0f),
            LightColor = new Color(0.94f, 0.025f, 0.22f),
            LightEnergy = 1.2f,
            OmniRange = 8.0f,
            Visible = false
        };
        AddChild(light);
        _telegraphLight = light;
    }

    private void AddVisual(string visualName, Mesh mesh, Vector3 position, Vector3 scale, Vector3? rotation = null)
    {
        var visual = new MeshInstance3D
        {
            Name = visualName,
            Mesh = mesh,
            Position = position,
            Scale = scale,
            MaterialOverride = _coreMaterial
        };
        if (rotation is { } angles)
            visual.Rotation = angles;
        AddChild(visual);
    }

    private void UpdateActVisuals()
    {
        if (_coreMaterial is null)
            return;

        Color phaseColor = CurrentAct switch
        {
            Act.One => new Color(0.24f, 0.27f, 0.34f),
            Act.Two => new Color(0.40f, 0.12f, 0.18f),
            Act.Three => new Color(0.23f, 0.07f, 0.19f),
            Act.Four => new Color(0.63f, 0.08f, 0.27f),
            _ => throw new ArgumentOutOfRangeException(nameof(CurrentAct))
        };
        _coreMaterial.SetShaderParameter("albedo_color", phaseColor);
        if (_telegraphLight is not null)
            _telegraphLight.LightColor = phaseColor.Lightened(0.35f);
    }

    private static string GetAttackName(Act act) => act switch
    {
        Act.One => "Paradox Lance",
        Act.Two => "Fracture Wave",
        Act.Three => "Time Shear",
        Act.Four => "Event Horizon",
        _ => throw new ArgumentOutOfRangeException(nameof(act))
    };

    private static float GetAttackRadius(Act act) => act switch
    {
        Act.One => 8.0f,
        Act.Two => 10.5f,
        Act.Three => 13.0f,
        Act.Four => 16.0f,
        _ => throw new ArgumentOutOfRangeException(nameof(act))
    };

    private static float GetAttackDamage(Act act) => act switch
    {
        Act.One => 16.0f,
        Act.Two => 23.0f,
        Act.Three => 31.0f,
        Act.Four => 40.0f,
        _ => throw new ArgumentOutOfRangeException(nameof(act))
    };

    private static float GetEffectiveAttackRadius(Act act)
    {
        float radius = GetAttackRadius(act);
        return GlobalManager.Instance.ShouldUseAoE() ? radius * 1.25f : radius;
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

    private static void EmitGambit(string name) => TryGetEventBus()?.EmitGambitExecuted(name);

    private static void EmitStat(string name, float value) => TryGetEventBus()?.EmitStatChanged(name, value);

    private static EventBus? TryGetEventBus()
    {
        try
        {
            EventBus eventBus = EventBus.Instance;
            return GodotObject.IsInstanceValid(eventBus) ? eventBus : null;
        }
        catch (InvalidOperationException)
        {
            GD.PushError("[OmniosFinalBossController] EventBus is unavailable.");
            return null;
        }
    }
}
