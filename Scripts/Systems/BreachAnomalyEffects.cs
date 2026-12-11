using System;
using System.Collections.Generic;
using System.IO;
using ConquerOfDarkness.Data.DTOs;
using Godot;
using Sinerys.Vision.Visuals.PointLineSystem;

namespace ConquerOfDarkness;

public partial class BreachAnomalyEffects : Node
{
    public const string MythicBossGroup = "MythicBosses";
    public const string SpectralAberrationGroup = "SpectralAberrations";
    private const string ConfigPath = "res://Data/Configs/breach_anomaly_effects.json";

    private readonly List<Node3D> _mythicBosses = new();
    private readonly List<Node3D> _spectralAberrations = new();
    private readonly List<Node3D> _pointLineRenderers = new();
    private readonly Dictionary<Node3D, bool> _spectralOriginalVisibility = new();
    private BreachAnomalyEffectsDto _config = null!;
    private PlayerController? _spectrumPlayer;
    private float _refreshElapsed;
    private float _spectrumDrainElapsed;
    private Vector3 _lensCenter;
    private bool _hasActiveLens;

    public static BreachAnomalyEffects? Instance { get; private set; }
    public bool IsGravitationalLensActive => _hasActiveLens;

    public override void _Ready()
    {
        if (Instance is not null && GodotObject.IsInstanceValid(Instance))
            throw new InvalidOperationException("Only one BreachAnomalyEffects node may be active.");

        Instance = this;
        _config = LoadConfig();
        RefreshSceneTargets();
        GD.Print("[BreachAnomalyEffects] Einstein lens and extended-spectrum systems ready.");
    }

    public override void _ExitTree()
    {
        RestoreSpectralVisibility();
        if (_config is not null)
            ClearLens();
        if (Instance == this)
            Instance = null;
    }

    public override void _Process(double delta)
    {
        float deltaSeconds = (float)delta;
        _refreshElapsed += deltaSeconds;
        if (_spectrumPlayer is { } drainingPlayer &&
            GodotObject.IsInstanceValid(drainingPlayer) &&
            drainingPlayer.IsInsideTree())
        {
            _spectrumDrainElapsed += deltaSeconds;
        }

        if (_refreshElapsed >= _config.RefreshIntervalSeconds)
        {
            _refreshElapsed %= _config.RefreshIntervalSeconds;
            RefreshSceneTargets();
            UpdateGravitationalLens();
            UpdateSpectrumVisibility();
            if (_spectrumPlayer is { } player &&
                GodotObject.IsInstanceValid(player) &&
                player.IsInsideTree())
            {
                player.DrainMentalStability(
                    _config.SpectrumStabilityDrainPerSecond * _spectrumDrainElapsed);
                _spectrumDrainElapsed = 0.0f;
            }
            else
            {
                _spectrumDrainElapsed = 0.0f;
            }
        }
    }

    public void SetSpectrumVisorActive(PlayerController player, bool active)
    {
        ArgumentNullException.ThrowIfNull(player);
        // Managed flag first: a disposed player throws on IsInstanceValid.
        if (player.IsTeardownStarted)
        {
            if (!active && ReferenceEquals(_spectrumPlayer, player))
            {
                _spectrumPlayer = null;
                _spectrumDrainElapsed = 0.0f;
            }
            return;
        }
        if (!GodotObject.IsInstanceValid(player))
            throw new ArgumentException("Spectrum visor player must be a valid Godot object.", nameof(player));

        if (active)
        {
            _spectrumPlayer = player;
            _spectrumDrainElapsed = 0.0f;
            GD.Print("[BreachAnomalyEffects] Extended spectrum enabled: infrasonic/UV signatures active.");
        }
        else if (ReferenceEquals(_spectrumPlayer, player))
        {
            _spectrumPlayer = null;
            _spectrumDrainElapsed = 0.0f;
        }

        UpdateSpectrumVisibility();
    }

    public void RegisterSpectralAberration(Node3D aberration, bool hideFromNormalVision = true)
    {
        ArgumentNullException.ThrowIfNull(aberration);
        if (!GodotObject.IsInstanceValid(aberration))
            throw new ArgumentException("Spectral aberration must be a valid Godot object.", nameof(aberration));

        aberration.AddToGroup(SpectralAberrationGroup);
        aberration.SetMeta("SpectralSignatureHidden", hideFromNormalVision);
        if (hideFromNormalVision)
            aberration.Visible = false;
        RefreshSceneTargets();
    }

    public Vector3 CurveProjectileDirection(
        Vector3 projectilePosition,
        Vector3 currentDirection,
        float deltaSeconds)
    {
        if (!_hasActiveLens || _mythicBosses.Count == 0)
            return currentDirection;

        Node3D? nearestBoss = null;
        float nearestDistanceSquared = _config.GravitationalLensRadius *
            _config.GravitationalLensRadius;
        foreach (Node3D boss in _mythicBosses)
        {
            if (!GodotObject.IsInstanceValid(boss) ||
                !boss.IsInsideTree() ||
                !boss.IsInGroup(MythicBossGroup))
                continue;

            float distanceSquared = projectilePosition.DistanceSquaredTo(boss.GlobalPosition);
            if (distanceSquared < nearestDistanceSquared)
            {
                nearestDistanceSquared = distanceSquared;
                nearestBoss = boss;
            }
        }

        if (nearestBoss is null)
            return currentDirection;

        Vector3 towardBoss = nearestBoss.GlobalPosition - projectilePosition;
        Vector3 bend = towardBoss - currentDirection * towardBoss.Dot(currentDirection);
        if (bend.LengthSquared() <= 0.000001f)
            return currentDirection;

        float proximity = 1.0f - Mathf.Sqrt(nearestDistanceSquared) /
            _config.GravitationalLensRadius;
        return (currentDirection + bend.Normalized() *
            (_config.ProjectileCurvatureStrength * proximity * deltaSeconds)).Normalized();
    }

    private static BreachAnomalyEffectsDto LoadConfig()
    {
        BreachAnomalyEffectsDto config = JsonDataLoader.Deserialize<BreachAnomalyEffectsDto>(ConfigPath)
            ?? throw new InvalidDataException($"Breach anomaly config '{ConfigPath}' is empty.");
        if (config.Version != "1.0.0" ||
            !float.IsFinite(config.GravitationalLensRadius) || config.GravitationalLensRadius <= 0.0f ||
            !float.IsFinite(config.GravitationalLensStrength) ||
            config.GravitationalLensStrength is < 0.0f or > 1.0f ||
            !float.IsFinite(config.ProjectileCurvatureStrength) || config.ProjectileCurvatureStrength < 0.0f ||
            !float.IsFinite(config.SpectrumDetectionRange) || config.SpectrumDetectionRange <= 0.0f ||
            !float.IsFinite(config.SpectrumStabilityDrainPerSecond) ||
            config.SpectrumStabilityDrainPerSecond < 0.0f ||
            !float.IsFinite(config.RefreshIntervalSeconds) ||
            config.RefreshIntervalSeconds is < 0.05f or > 5.0f)
        {
            throw new InvalidDataException($"Breach anomaly config '{ConfigPath}' contains invalid values.");
        }

        return config;
    }

    private void RefreshSceneTargets()
    {
        _mythicBosses.Clear();
        foreach (Node node in GetTree().GetNodesInGroup(MythicBossGroup))
        {
            if (node is Node3D boss && GodotObject.IsInstanceValid(boss))
                _mythicBosses.Add(boss);
        }

        _spectralAberrations.Clear();
        foreach (Node node in GetTree().GetNodesInGroup(SpectralAberrationGroup))
        {
            if (node is Node3D aberration && GodotObject.IsInstanceValid(aberration))
                _spectralAberrations.Add(aberration);
        }

        _pointLineRenderers.Clear();
        foreach (Node node in GetTree().GetNodesInGroup("PointLineRenderers"))
        {
            if (node is Node3D renderer && GodotObject.IsInstanceValid(renderer))
                _pointLineRenderers.Add(renderer);
        }
    }

    private void UpdateGravitationalLens()
    {
        Node3D? nearestBoss = null;
        float nearestDistanceSquared = float.PositiveInfinity;
        Vector3 cameraPosition = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
        foreach (Node3D boss in _mythicBosses)
        {
            if (!GodotObject.IsInstanceValid(boss) ||
                !boss.IsInsideTree() ||
                !boss.IsInGroup(MythicBossGroup))
                continue;

            float distanceSquared = cameraPosition.DistanceSquaredTo(boss.GlobalPosition);
            if (distanceSquared < nearestDistanceSquared)
            {
                nearestDistanceSquared = distanceSquared;
                nearestBoss = boss;
            }
        }

        if (nearestBoss is null)
        {
            if (_hasActiveLens)
                ClearLens();
            return;
        }

        _lensCenter = nearestBoss.GlobalPosition;
        _hasActiveLens = true;
        ApplyLensToRenderers(_lensCenter, _config.GravitationalLensRadius, _config.GravitationalLensStrength);
    }

    private void UpdateSpectrumVisibility()
    {
        bool visorActive = _spectrumPlayer is { } player &&
            GodotObject.IsInstanceValid(player) &&
            player.IsInsideTree();
        float detectionRangeSquared = _config.SpectrumDetectionRange * _config.SpectrumDetectionRange;

        foreach (Node3D aberration in _spectralAberrations)
        {
            if (!GodotObject.IsInstanceValid(aberration) || !aberration.IsInsideTree())
                continue;

            bool originallyVisible = !aberration.HasMeta("SpectralSignatureHidden") ||
                !aberration.GetMeta("SpectralSignatureHidden").AsBool();
            if (!_spectralOriginalVisibility.ContainsKey(aberration))
                _spectralOriginalVisibility.Add(aberration, aberration.Visible);

            bool detected = visorActive &&
                _spectrumPlayer!.GlobalPosition.DistanceSquaredTo(aberration.GlobalPosition) <= detectionRangeSquared;
            bool targetVisibility = originallyVisible || detected;
            if (aberration.Visible != targetVisibility)
                aberration.Visible = targetVisibility;

            if (!detected && _spectralOriginalVisibility.TryGetValue(aberration, out bool originalVisibility))
            {
                aberration.Visible = originalVisibility;
                _spectralOriginalVisibility.Remove(aberration);
            }
        }
    }

    private void RestoreSpectralVisibility()
    {
        foreach (KeyValuePair<Node3D, bool> item in _spectralOriginalVisibility)
        {
            if (GodotObject.IsInstanceValid(item.Key))
                item.Key.Visible = item.Value;
        }
        _spectralOriginalVisibility.Clear();
        _spectrumPlayer = null;
    }

    private void ClearLens()
    {
        _hasActiveLens = false;
        _lensCenter = Vector3.Zero;
        ApplyLensToRenderers(Vector3.Zero, _config.GravitationalLensRadius, 0.0f);
    }

    private void ApplyLensToRenderers(Vector3 center, float radius, float strength)
    {
        foreach (Node3D node in _pointLineRenderers)
        {
            if (!GodotObject.IsInstanceValid(node))
                continue;

            switch (node)
            {
                case PointCloudRenderer points:
                    points.SetGravitationalLens(center, radius, strength);
                    break;
                case LineChainRenderer lines:
                    lines.SetGravitationalLens(center, radius, strength);
                    break;
            }
        }
    }
}
