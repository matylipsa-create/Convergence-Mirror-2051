using System;
using Godot;

namespace ConquerOfDarkness;

public enum MemoryEventKind
{
    DamageTaken,
    AllyDown,
    PlayerNearby,
    Weather
}

public readonly record struct MemoryEvent(
    MemoryEventKind Kind,
    float Value,
    StringName SourceId,
    ulong TimestampUsec);
