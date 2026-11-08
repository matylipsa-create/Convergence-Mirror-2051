using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class ColossalWeakPoint : Area3D, IDamageReceiver
{
    [Export(PropertyHint.Range, "1.0,10000.0,1.0")]
    public float Health { get; set; } = 250.0f;

    [Export(PropertyHint.Range, "1.0,20.0,0.1")]
    public float DamageMultiplier { get; set; } = 2.0f;

    private ColossalEntity? _boss;
    private bool _depleted;

    public bool IsDepleted => _depleted;

    public override void _Ready()
    {
        _boss = GetParent() as ColossalEntity;
        if (_boss is null)
        {
            throw new InvalidOperationException(
                "ColossalWeakPoint must be a direct child of ColossalEntity.");
        }

        Health = Mathf.Max(1.0f, Health);
        Monitoring = true;
        AddToGroup("WeakPoints");
        _boss.RegisterWeakPoint(this);
    }

    public void ApplyDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount), "Damage must be finite and non-negative.");
        }

        if (_depleted || amount <= 0.0f)
        {
            return;
        }

        _boss?.ApplyWeakPointDamage(this, amount);
        ApplyDamageWithoutBossDamage(amount);
    }

    internal void ApplyDamageWithoutBossDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount), "Damage must be finite and non-negative.");
        }

        if (_depleted || amount <= 0.0f)
        {
            return;
        }

        Health = Mathf.Max(0.0f, Health - amount);
        if (Health <= 0.0f)
        {
            _depleted = true;
            Monitoring = false;
            _boss?.WeakPointDepleted(this);
        }
    }
}
