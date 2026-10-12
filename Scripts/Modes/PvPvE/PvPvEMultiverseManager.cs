using System;
using System.Collections.Generic;
using ConquerOfDarkness.Core;
using Godot;

namespace ConquerOfDarkness.Modes.PvPvE;

public enum PvPvEBiome
{
    GenevaRuins,
    Tunnels,
    BioluminescentJungle,
    CryogenicSnow,
    RadioactiveDesert
}

[GlobalClass]
public partial class PvPvEMultiverseManager : Node
{
    private const string BiomeStateStat = "pvpve.biome";
    private static readonly IReadOnlyList<PvPvEBiome> Biomes =
        Array.AsReadOnly(Enum.GetValues<PvPvEBiome>());

    [Signal]
    public delegate void BiomeChangedEventHandler(int biomeIndex);

    [Export(PropertyHint.Range, "1.0,3600.0,1.0")]
    public double BiomeRotationIntervalSeconds { get; set; } = 300.0;

    public static IReadOnlyList<PvPvEBiome> AllBiomes => Biomes;

    public PvPvEBiome CurrentBiome { get; private set; } = PvPvEBiome.GenevaRuins;

    private EventBus? _eventBus;
    private int _biomeCount;
    private double _rotationElapsedSeconds;

    public override void _Ready()
    {
        if (!double.IsFinite(BiomeRotationIntervalSeconds) ||
            BiomeRotationIntervalSeconds <= 0.0)
        {
            throw new InvalidOperationException(
                "BiomeRotationIntervalSeconds must be finite and greater than zero.");
        }

        _biomeCount = Biomes.Count;
        if (_biomeCount == 0)
        {
            throw new InvalidOperationException("At least one PvPvE biome must be defined.");
        }

        _eventBus = TryGetEventBus();
        if (_eventBus is not null)
        {
            _eventBus.OnStatChanged += OnStatChanged;
        }
    }

    public override void _ExitTree()
    {
        if (_eventBus is not null && GodotObject.IsInstanceValid(_eventBus))
        {
            _eventBus.OnStatChanged -= OnStatChanged;
        }

        _eventBus = null;
    }

    public override void _Process(double delta)
    {
        if (!double.IsFinite(delta) || delta < 0.0)
        {
            GD.PushWarning($"[PvPvEMultiverseManager] Ignoring invalid process delta: {delta}.");
            return;
        }

        _rotationElapsedSeconds += delta;
        if (_rotationElapsedSeconds < BiomeRotationIntervalSeconds)
        {
            return;
        }

        _rotationElapsedSeconds %= BiomeRotationIntervalSeconds;
        AdvanceBiome();
    }

    public void SetBiome(PvPvEBiome biome)
    {
        ValidateBiome(biome);
        ApplyBiome(biome, publishToEventBus: true);
    }

    public void AdvanceBiome()
    {
        if (_biomeCount == 0)
        {
            _biomeCount = Biomes.Count;
        }

        int nextIndex = ((int)CurrentBiome + 1) % _biomeCount;
        SetBiome((PvPvEBiome)nextIndex);
    }

    private void OnStatChanged(string statName, float value)
    {
        if (!string.Equals(statName, BiomeStateStat, StringComparison.Ordinal))
        {
            return;
        }

        if (!float.IsFinite(value) ||
            value != MathF.Truncate(value) ||
            value < 0.0f ||
            value >= _biomeCount)
        {
            GD.PushWarning(
                $"[PvPvEMultiverseManager] Invalid biome index received: {value}.");
            return;
        }

        ApplyBiome((PvPvEBiome)(int)value, publishToEventBus: false);
    }

    private void ApplyBiome(PvPvEBiome biome, bool publishToEventBus)
    {
        if (CurrentBiome == biome)
        {
            return;
        }

        CurrentBiome = biome;
        EmitSignal(SignalName.BiomeChanged, (int)biome);

        if (publishToEventBus &&
            _eventBus is not null &&
            GodotObject.IsInstanceValid(_eventBus))
        {
            _eventBus.EmitStatChanged(BiomeStateStat, (float)biome);
        }
    }

    private void ValidateBiome(PvPvEBiome biome)
    {
        if (!Enum.IsDefined(biome) || (int)biome < 0 || (int)biome >= Biomes.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(biome),
                biome,
                "Unknown PvPvE biome.");
        }
    }

    private static EventBus? TryGetEventBus()
    {
        try
        {
            EventBus eventBus = EventBus.Instance;
            return GodotObject.IsInstanceValid(eventBus) ? eventBus : null;
        }
        catch (InvalidOperationException)
        {
            GD.PushError(
                "[PvPvEMultiverseManager] EventBus.Instance is unavailable. " +
                "Biome changes will remain local.");
            return null;
        }
    }
}
