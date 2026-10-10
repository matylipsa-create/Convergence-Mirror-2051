using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ConquerOfDarkness.Data.DTOs;
using Godot;

namespace ConquerOfDarkness.UI;

[GlobalClass]
public partial class TacticalRadarMapUI : Control
{
    private static readonly Color SafeRouteColor = new(0.15f, 0.82f, 1.0f, 0.72f);
    private static readonly Color SafeNodeColor = new(0.34f, 0.92f, 1.0f);
    private static readonly Color BreachColor = new(0.82f, 0.24f, 1.0f);
    private static readonly Color AcidColor = new(0.38f, 1.0f, 0.22f);
    private const float RadarMargin = 14.0f;
    private const float NodeRadius = 7.0f;

    private readonly List<RadarEntry> _entries = new();
    private DataMasterLoader? _dataMaster;
    private TacticalRadarDto? _radarConfig;
    private BreachDirective _directive = new(1.0f, 40, false, 0.0f);
    private ShaderMaterial? _projectionMaterial;
    private RadarEntry? _selectedEntry;

    [Signal]
    public delegate void EntrySelectedEventHandler(string entryId, bool isSubBreach);

    public string SelectedEntryTitle => _selectedEntry?.Title ?? string.Empty;
    public int DisplayedEntryCount => _entries.Count;
    public int EstimatedNearbyHordeUnits => _directive.RecommendedNearbyHordeUnits;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        Shader? projectionShader = GD.Load<Shader>(
            "res://Shaders/PointLine/tactical_radar_projection.gdshader");
        if (projectionShader is null)
            throw new InvalidOperationException("Tactical radar projection shader could not be loaded.");

        _projectionMaterial = new ShaderMaterial { Shader = projectionShader };
        Material = _projectionMaterial;
    }

    public void Initialize(
        DataMasterLoader dataMaster,
        float mentalStability,
        TacticalRadarDto? radarConfig = null)
    {
        ArgumentNullException.ThrowIfNull(dataMaster);
        _dataMaster = dataMaster;
        _radarConfig = radarConfig;
        if (radarConfig is not null &&
            !string.Equals(
                radarConfig.ContinentId,
                dataMaster.Continent.ContinentId,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                $"Radar configuration '{radarConfig.ContinentId}' does not match the loaded continent.");
        }
        Refresh(mentalStability);
    }

    public void Refresh(float mentalStability = 1.0f)
    {
        if (!float.IsFinite(mentalStability) || mentalStability is < 0.0f or > 1.0f)
            throw new ArgumentOutOfRangeException(nameof(mentalStability));

        if (_dataMaster is null)
            throw new InvalidOperationException("Initialize the tactical radar before refreshing it.");
        if (!_dataMaster.IsLoaded ||
            !_dataMaster.Continents.TryGet(
                _dataMaster.Continent.ContinentId,
                out ContinentCampaignProfile? continent) ||
            continent is null)
        {
            throw new InvalidOperationException("Tactical radar could not resolve the loaded continent catalog.");
        }

        _directive = BreachDirectorAI.CalculateDirective(mentalStability);
        _entries.Clear();
        int campaignNodeCount = continent.CampaignNodes.Count;
        for (int index = 0; index < campaignNodeCount; index++)
        {
            ContinentCampaignNode node = continent.CampaignNodes[index];
            float angle = Mathf.Tau * index / Math.Max(1, campaignNodeCount);
            _entries.Add(new RadarEntry(
                node.NodeId,
                node.Title,
                false,
                new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                node.EnvironmentalParameters.BreachInstability,
                node.SpawnTable,
                ResolveRouteColor(node.NodeId, SafeNodeColor)));
        }

        IReadOnlyList<DynamicSubBreach> activeBreaches =
            _dataMaster.GetActiveSubBreaches(DateTimeOffset.UtcNow);
        for (int index = 0; index < activeBreaches.Count; index++)
        {
            DynamicSubBreach breach = activeBreaches[index];
            float angle = Mathf.Tau * (index + 0.5f) / Math.Max(1, activeBreaches.Count);
            _entries.Add(new RadarEntry(
                breach.SubBreachId,
                breach.Title,
                true,
                new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                breach.EnvironmentalParameters.BreachInstability,
                breach.SpawnTable,
                ResolveRouteColor(breach.SubBreachId, BreachColor)));
        }

        bool hasActiveBreach = activeBreaches.Count > 0;
        Color projectionColor = hasActiveBreach
            ? GetActiveRouteColor()
            : SafeRouteColor;
        _projectionMaterial?.SetShaderParameter("projection_color", projectionColor);
        _projectionMaterial?.SetShaderParameter(
            "breach_instability",
            Mathf.Max(GetMaximumBreachInstability(), _directive.PhantomUiJitter));
        QueueRedraw();
    }

    public override void _Draw()
    {
        float radius = Mathf.Max(0.0f, Mathf.Min(Size.X, Size.Y) * 0.5f - RadarMargin);
        if (radius <= NodeRadius)
            return;

        Vector2 center = Size * 0.5f;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0.015f, 0.035f, 0.08f, 0.90f), true);
        for (int ring = 1; ring <= 3; ring++)
            DrawArc(center, radius * ring / 3.0f, 0.0f, Mathf.Tau, 64, SafeRouteColor, 1.0f);
        DrawLine(new Vector2(center.X - radius, center.Y), new Vector2(center.X + radius, center.Y), SafeRouteColor);
        DrawLine(new Vector2(center.X, center.Y - radius), new Vector2(center.X, center.Y + radius), SafeRouteColor);
        DrawCircle(center, 3.5f, AcidColor);

        Font font = ThemeDB.FallbackFont
            ?? throw new InvalidOperationException("Godot fallback font is unavailable.");
        DrawString(font, new Vector2(10.0f, 18.0f), "TACTICAL RADAR / GIS", HorizontalAlignment.Left, -1, 12, Colors.White);
        if (_radarConfig is { } radar)
        {
            DrawString(
                font,
                new Vector2(10.0f, 32.0f),
                $"{radar.RegionName}  {radar.GeoCenter.Latitude:F3}, {radar.GeoCenter.Longitude:F3}",
                HorizontalAlignment.Left,
                Size.X - 20.0f,
                9,
                SafeRouteColor);
        }
        for (int index = 0; index < _entries.Count; index++)
        {
            RadarEntry entry = _entries[index];
            Vector2 nodePosition = center + entry.Direction * radius * 0.72f;
            Color entryColor = entry.RouteColor;
            DrawLine(center, nodePosition, entryColor.Darkened(0.18f));
            if (_selectedEntry?.Id == entry.Id)
                DrawArc(nodePosition, NodeRadius + 3.0f, 0.0f, Mathf.Tau, 24, Colors.White, 1.5f);
            DrawCircle(nodePosition, NodeRadius, entryColor);
            DrawString(
                font,
                nodePosition + new Vector2(NodeRadius + 4.0f, 4.0f),
                entry.Title,
                HorizontalAlignment.Left,
                122.0f,
                10,
                Colors.White);
        }

        if (_dataMaster is { } master)
        {
            WorldMetrics metrics = master.WorldState.WorldMetrics;
            float footerY = Size.Y - 10.0f;
            DrawString(
                font,
                new Vector2(10.0f, Size.Y - 10.0f),
                $"NEARBY HORDE  {_directive.RecommendedNearbyHordeUnits}  |  HQ {metrics.HqStability:F0}%  |  LOOT {metrics.TotalLootPoints}",
                HorizontalAlignment.Left,
                Size.X - 20.0f,
                10,
                AcidColor);
            if (_selectedEntry is { } selected)
            {
                footerY -= 14.0f;
                DrawString(
                    font,
                    new Vector2(10.0f, footerY),
                    $"{selected.Title}  |  STD {selected.SpawnTable.StandardUnits.Count}  ELITE/BOSS {selected.SpawnTable.ElitesOrBosses.Count}",
                    HorizontalAlignment.Left,
                    Size.X - 20.0f,
                    9,
                    Colors.White);
            }
        }
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mouse)
            return;

        float radius = Mathf.Max(0.0f, Mathf.Min(Size.X, Size.Y) * 0.5f - RadarMargin);
        Vector2 center = Size * 0.5f;
        float nearestDistance = NodeRadius * NodeRadius;
        RadarEntry? nearest = null;
        foreach (RadarEntry entry in _entries)
        {
            Vector2 position = center + entry.Direction * radius * 0.72f;
            float distance = position.DistanceSquaredTo(mouse.Position);
            if (distance <= nearestDistance)
            {
                nearestDistance = distance;
                nearest = entry;
            }
        }

        if (nearest is not { } selected)
            return;
        _selectedEntry = selected;
        EmitSignal(SignalName.EntrySelected, selected.Id, selected.IsSubBreach);
        QueueRedraw();
        AcceptEvent();
    }

    private float GetMaximumBreachInstability()
    {
        float instability = 0.0f;
        foreach (RadarEntry entry in _entries)
            instability = Mathf.Max(instability, entry.BreachInstability);
        return instability;
    }

    private Color GetActiveRouteColor()
    {
        foreach (RadarEntry entry in _entries)
        {
            if (entry.IsSubBreach)
                return entry.RouteColor;
        }

        return AcidColor;
    }

    private Color ResolveRouteColor(string nodeId, Color fallback)
    {
        if (_radarConfig is null)
            return fallback;

        foreach (TacticalRadarRouteDto route in _radarConfig.Routes)
        {
            if (string.Equals(route.NodeId, nodeId, StringComparison.OrdinalIgnoreCase))
                return ParseHexColor(route.ShaderColorHex);
        }

        return fallback;
    }

    private static Color ParseHexColor(string hex)
    {
        uint rgb = uint.Parse(
            hex.AsSpan(1),
            NumberStyles.HexNumber,
            CultureInfo.InvariantCulture);
        return new Color(
            ((rgb >> 16) & 0xFF) / 255.0f,
            ((rgb >> 8) & 0xFF) / 255.0f,
            (rgb & 0xFF) / 255.0f);
    }

    private sealed record RadarEntry(
        string Id,
        string Title,
        bool IsSubBreach,
        Vector2 Direction,
        float BreachInstability,
        CampaignSpawnTable SpawnTable,
        Color RouteColor);
}
