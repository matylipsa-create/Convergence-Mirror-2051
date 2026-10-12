using System;
using Godot;

namespace ConquerOfDarkness.Core;

public enum ItemRarity
{
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary
}

[GlobalClass]
public partial class EventBus : Node
{
    private static EventBus? _instance;

    public static EventBus Instance =>
        _instance ?? throw new InvalidOperationException("EventBus is not initialized.");

    public event Action<CharacterBody3D>? OnSquadMemberSwitched;
    public event Action<ItemRarity, string>? OnLootDropped;
    public event Action<string, float>? OnStatChanged;
    public event Action<string>? OnGambitExecuted;
    public event Action<string>? OnErrorLogged;

    public override void _EnterTree()
    {
        if (_instance is not null && _instance != this)
        {
            GD.PushError("[EventBus] A duplicate instance was rejected.");
            QueueFree();
            return;
        }

        _instance = this;
    }

    public override void _ExitTree()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public void EmitSquadMemberSwitched(CharacterBody3D newMember)
    {
        ArgumentNullException.ThrowIfNull(newMember);
        OnSquadMemberSwitched?.Invoke(newMember);
    }

    public void EmitLootDropped(ItemRarity rarity, string itemName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemName);
        OnLootDropped?.Invoke(rarity, itemName);
    }

    public void EmitStatChanged(string statName, float value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(statName);
        OnStatChanged?.Invoke(statName, value);
    }

    public void EmitGambitExecuted(string gambitName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gambitName);
        OnGambitExecuted?.Invoke(gambitName);
    }

    public void EmitErrorLogged(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        OnErrorLogged?.Invoke(message);
    }
}
