using System;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class Destructible : StaticBody3D, IDamageReceiver
{
    [Signal]
    public delegate void DestroyedEventHandler(Vector3 position);

    [Signal]
    public delegate void DamagedEventHandler(float amount, float remaining);

    [Export(PropertyHint.Range, "1.0,100000.0,1.0")]
    public float MaxHealth { get; set; } = 100.0f;

    [Export]
    public PackedScene? DebrisScene { get; set; }

    public float CurrentHealth { get; private set; }

    public bool IsDestroyed { get; private set; }

    public override void _Ready()
    {
        if (!float.IsFinite(MaxHealth) || MaxHealth <= 0.0f)
            throw new InvalidOperationException("Destructible MaxHealth must be finite and positive.");

        CurrentHealth = MaxHealth;
    }

    public void ApplyDamage(float amount) => ReceiveDamage(amount);

    public void ReceiveDamage(float amount)
    {
        if (!float.IsFinite(amount) || amount < 0.0f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Damage must be finite and non-negative.");
        if (IsDestroyed || amount == 0.0f)
            return;

        CurrentHealth = Mathf.Max(0.0f, CurrentHealth - amount);
        EmitSignal(SignalName.Damaged, amount, CurrentHealth);
        if (CurrentHealth > 0.0f)
            return;

        IsDestroyed = true;
        EmitSignal(SignalName.Destroyed, GlobalPosition);
        SpawnDebris();
        QueueFree();
    }

    private void SpawnDebris()
    {
        if (DebrisScene?.Instantiate() is not Node3D debris)
            return;

        Node? parent = GetParent();
        if (parent is null)
        {
            debris.Free();
            return;
        }

        parent.AddChild(debris);
        debris.GlobalPosition = GlobalPosition;
        if (debris is DebrisPiece debrisPiece)
        {
            debrisPiece.Launch(
                Vector3.Zero,
                new Vector3(1.0f, 2.0f, 0.0f),
                new Vector3(0.0f, 1.5f, 0.0f));
        }
    }
}
