using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.AI.Executors;

public sealed class GambitExecutorContext
{
    public GambitExecutorContext(Node3D npc, string? npcId = null)
    {
        Npc = npc ?? throw new ArgumentNullException(nameof(npc));
        NpcId = string.IsNullOrWhiteSpace(npcId) ? npc.Name.ToString() : npcId;
        if (string.IsNullOrWhiteSpace(NpcId))
            NpcId = npc.GetInstanceId().ToString();
    }

    public Node3D Npc { get; }
    public string NpcId { get; private set; }
    public IReadOnlyList<Node3D> NearbyEnemies { get; init; } = Array.Empty<Node3D>();
    public IReadOnlyList<Node3D> Allies { get; init; } = Array.Empty<Node3D>();
    public Node3D? InjuredAlly { get; init; }
    public Node3D? AttackedAlly { get; init; }
    public Node3D? Vip { get; init; }
    public Node3D? Objective { get; init; }
    public Node3D? StarGate { get; init; }
    public bool MedkitAvailable { get; init; }
    public bool GrenadeAvailable { get; init; }
    public float HealAmount { get; init; } = 30.0f;
    public float GrenadeDamage { get; init; } = 60.0f;
    public float GrenadeRadius { get; init; } = 5.0f;
    public Func<bool>? ConsumeMedkit { get; init; }
    public Func<bool>? ConsumeGrenade { get; init; }
    public Func<Node3D, float, bool>? HealTarget { get; init; }
    public Action<Node3D>? SetTarget { get; init; }
    public Action<Node3D>? ProtectAlly { get; init; }
}
