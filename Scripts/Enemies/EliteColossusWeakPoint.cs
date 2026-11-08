using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class EliteColossusWeakPoint : Area3D, IDamageReceiver
{
    [Export(PropertyHint.Range, "1.0,10000.0,1.0")]
    public float Health { get; set; } = 1000.0f;

    [Export(PropertyHint.Range, "1.0,20.0,0.1")]
    public float DamageMultiplier { get; set; } = 3.0f;

    private EliteColossus? _colossus;
    private float _maximumHealth;

    public override void _Ready()
    {
        _colossus = GetParent() as EliteColossus
            ?? throw new InvalidOperationException(
                "Elite Colossus weak point must be a direct child of EliteColossus.");
        if (!float.IsFinite(Health) || Health <= 0.0f ||
            !float.IsFinite(DamageMultiplier) || DamageMultiplier < 1.0f)
        {
            throw new InvalidOperationException("Elite Colossus weak point settings are invalid.");
        }

        _maximumHealth = Health;
        Monitoring = true;
    }

    public void ApplyDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount));
        if (amount <= 0.0f || Health <= 0.0f)
            return;

        Health = Mathf.Max(0.0f, Health - amount);
        _colossus?.ApplyDamage(amount * DamageMultiplier);
        if (Health <= 0.0f)
            Monitoring = false;
    }

    internal void ResetForPool()
    {
        Health = _maximumHealth;
        Monitoring = true;
        SetDeferred("collision_layer", 2u);
    }

    internal void SetPoolActive(bool active)
    {
        Monitoring = active;
        SetDeferred("collision_layer", active ? 2u : 0u);
    }
}
