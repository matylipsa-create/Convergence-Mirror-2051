using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Godot;
using Convergence.UI;
using ConquerOfDarkness;
using ConquerOfDarkness.Data.DTOs;
using Sinerys.Vision.Campaign;
using Sinerys.Vision.Core;
using Sinerys.Vision.Visuals.PointLineSystem;
using ConquerOfDarkness.UI;

namespace Sinerys.Vision.Modes.Campaign;

public partial class CampaignGraphController : Node3D
{
    private const float MapScale = 0.08f;
    private const float NodeHitRadius = 1.15f;
    private const string PointRendererPath = "CampaignNodes/PointCloudRenderer";
    private const string LineRendererPath = "CampaignConnections/LineChainRenderer";

    private static readonly Color ActiveNodeColor = new(0.12f, 0.95f, 1.0f);
    private static readonly Color LockedNodeColor = new(0.16f, 0.19f, 0.23f);
    private static readonly Color CompletedNodeColor = new(0.17f, 0.9f, 0.43f);
    private static readonly Color ConnectionColor = new(0.36f, 0.4f, 0.44f);

    private readonly Dictionary<int, Vector2> _nodePositions = new();
    private PointCloudRenderer? _pointRenderer;
    private LineChainRenderer? _lineRenderer;
    private Camera3D? _camera;
    private Node3D? _nodesContainer;
    private Label? _statusLabel;
    private CampaignManager? _campaignManager;
    private UserSettingsManager? _userSettings;
    private DataMasterLoader? _dataMaster;
    private SpecializedGameData? _specializedData;
    private TacticalRadarMapUI? _tacticalRadar;
    private ArsenalCatalog? _arsenalCatalog;
    private PlayerController? _player;
    private int _focusedNodeId;

    [Signal]
    public delegate void NodeSelectedEventHandler(int nodeId);

    public int RenderedNodeCount => _nodePositions.Count;
    public int RenderedConnectionCount => _lineRenderer?.LineCount ?? 0;
    public int CurrentSelectedNodeId => _campaignManager?.CurrentNodeId ?? 0;
    public int FocusedNodeId => _focusedNodeId;
    public DataMasterLoader? MasterData => _dataMaster;

    public override void _Ready()
    {
        UiNavigation.EnsureGamepadNavigationActions();
        _userSettings = GetTree().Root.GetNodeOrNull<UserSettingsManager>("/root/UserSettingsManager")
            ?? throw new InvalidOperationException("UserSettingsManager autoload is unavailable.");
        _campaignManager = CampaignManager.Instance;
        if (_campaignManager is null)
            throw new InvalidOperationException("Campaign graph requires the existing CampaignManager.");

        _dataMaster = new DataMasterLoader();
        _dataMaster.LoadAllGameSystems();
        _specializedData = new SpecializedDataMasterLoader().LoadAll(_dataMaster.Continent);
        if (!string.Equals(
                _specializedData.TacticalRadar.ContinentId,
                _dataMaster.Continent.ContinentId,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(
                "Tactical radar configuration does not match the loaded campaign continent.");
        }

        _arsenalCatalog = _specializedData.ArsenalCatalog;
        _pointRenderer = GetNodeOrNull<PointCloudRenderer>(PointRendererPath);
        _lineRenderer = GetNodeOrNull<LineChainRenderer>(LineRendererPath);
        _nodesContainer = GetNodeOrNull<Node3D>("CampaignNodes");
        _camera = GetNodeOrNull<Camera3D>("TacticalCamera3D");
        _statusLabel = GetNodeOrNull<Label>("Interface/StatusLabel");
        if (_pointRenderer is null || _lineRenderer is null ||
            _nodesContainer is null || _camera is null || _statusLabel is null)
        {
            throw new InvalidOperationException(
                "CampaignGraph scene is missing a required renderer, container, camera, or status label.");
        }

        CanvasLayer interfaceLayer = GetNode<CanvasLayer>("Interface");
        _tacticalRadar = new TacticalRadarMapUI
        {
            Name = "TacticalRadarMapUI",
            AnchorLeft = 1.0f,
            AnchorTop = 1.0f,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -356.0f,
            OffsetTop = -348.0f,
            OffsetRight = -16.0f,
            OffsetBottom = -16.0f,
            ZIndex = 10
        };
        _tacticalRadar.EntrySelected += OnRadarEntrySelected;
        interfaceLayer.AddChild(_tacticalRadar);
        _player = GetTree().GetFirstNodeInGroup("Player") as PlayerController;
        if (_player is not null)
            _player.MentalStabilityChanged += OnMentalStabilityChanged;
        _tacticalRadar.Initialize(
            _dataMaster,
            GetOperatorMentalStability(),
            _specializedData.TacticalRadar);

        _campaignManager.CampaignMapUpdated += RefreshGraph;
        _campaignManager.MapReady += RefreshGraph;
        RefreshGraph();
    }

    public override void _Process(double delta)
    {
        if (Input.IsActionJustPressed("move_left") ||
            Input.IsActionJustPressed("move_forward") ||
            Input.IsActionJustPressed("ui_left") ||
            Input.IsActionJustPressed("ui_up"))
            MoveNodeFocus(-1);
        else if (Input.IsActionJustPressed("move_right") ||
                 Input.IsActionJustPressed("move_back") ||
                 Input.IsActionJustPressed("ui_right") ||
                 Input.IsActionJustPressed("ui_down"))
            MoveNodeFocus(1);
        else if (Input.IsActionJustPressed("interact") ||
                 Input.IsActionJustPressed("ui_accept"))
            SelectNode(_focusedNodeId);
    }

    public override void _ExitTree()
    {
        if (_campaignManager is not null)
        {
            _campaignManager.CampaignMapUpdated -= RefreshGraph;
            _campaignManager.MapReady -= RefreshGraph;
        }
        if (_tacticalRadar is not null)
            _tacticalRadar.EntrySelected -= OnRadarEntrySelected;
        if (_player is not null && GodotObject.IsInstanceValid(_player))
            _player.MentalStabilityChanged -= OnMentalStabilityChanged;
    }

    public void SelectNode(int nodeId)
    {
        if (_campaignManager is null)
            throw new InvalidOperationException("CampaignManager is not initialized.");

        CampaignNode? node = _campaignManager.GetNode(nodeId);
        if (node is null || !node.IsUnlocked || node.IsCompleted)
            return;

        EmitSignal(SignalName.NodeSelected, nodeId);
        _campaignManager.SelectNode(nodeId);
        RefreshGraph();
    }

    public void RefreshGraph()
    {
        if (_campaignManager is null || _pointRenderer is null || _lineRenderer is null)
            return;
        if (_campaignManager.Nodes.Count == 0)
            throw new InvalidDataException("The generated boss roster did not produce campaign nodes.");

        IReadOnlyList<CampaignNode> nodes = GetCampaignNodes();
        if (!nodes.Any(node => node.Id == _focusedNodeId))
            _focusedNodeId = nodes.FirstOrDefault(node => node.IsUnlocked && !node.IsCompleted)?.Id
                ?? nodes[0].Id;

        PointLineData pointLineData = ConvertNodesToPointLineData(nodes, _focusedNodeId);
        _pointRenderer.SetPoints(pointLineData.Points);
        _lineRenderer.SetGeometry(pointLineData.Points, pointLineData.Lines);
        if (_statusLabel is not null)
        {
            int completedCount = 0;
            foreach (CampaignNode node in nodes)
            {
                if (node.IsCompleted)
                    completedCount++;
            }

            CampaignNode focusedNode = nodes.First(node => node.Id == _focusedNodeId);
            string availability = focusedNode.IsCompleted
                ? "COMPLETED"
                : focusedNode.IsUnlocked ? "READY" : "LOCKED";
            UserSettingsManager settings = _userSettings
                ?? throw new InvalidOperationException("Campaign controls are not initialized.");
            _statusLabel.Text =
                $"{focusedNode.Name.ToUpperInvariant()}  [{availability}]\n" +
                $"BIOME: {focusedNode.BiomeId}\n" +
                $"MECHANIC PROFILE: {focusedNode.BossMechanic}\n" +
                $"{completedCount}/{nodes.Count} bosses complete\n" +
                $"Move [{settings.GetKeyBinding("move_forward")}/{settings.GetKeyBinding("move_left")}/" +
                $"{settings.GetKeyBinding("move_back")}/{settings.GetKeyBinding("move_right")}] / Arrows / D-Pad: navigate   " +
                $"[{settings.GetKeyBinding("interact")}] / Enter / A: select";
        }
        _tacticalRadar?.Refresh(GetOperatorMentalStability());
    }

    public IReadOnlyList<OperatorArsenalLoadout> BuildEcoOneLoadout(
        IReadOnlyList<string> operatorIds,
        IReadOnlyDictionary<string, IReadOnlyList<string>> assignments) =>
        (_arsenalCatalog
            ?? throw new InvalidOperationException("Campaign arsenal catalog is not initialized."))
            .BuildEcoOneLoadout(operatorIds, assignments);

    private float GetOperatorMentalStability() =>
        _player is { } player && GodotObject.IsInstanceValid(player)
            ? player.MentalStability
            : 1.0f;

    private void OnMentalStabilityChanged(float stability) =>
        _tacticalRadar?.Refresh(stability);

    private void OnRadarEntrySelected(string entryId, bool isSubBreach)
    {
        if (_statusLabel is null || _dataMaster is null)
            return;

        string entryName;
        if (isSubBreach)
        {
            DynamicSubBreach? breach = _dataMaster.Continent.DynamicSubBreaches.Nodes.Find(
                candidate => string.Equals(
                    candidate.SubBreachId,
                    entryId,
                    StringComparison.OrdinalIgnoreCase));
            entryName = breach?.Title ?? entryId;
        }
        else
        {
            ContinentCampaignNode? node = _dataMaster.Continent.CampaignNodes.Find(
                candidate => string.Equals(
                    candidate.NodeId,
                    entryId,
                    StringComparison.OrdinalIgnoreCase));
            entryName = node?.Title ?? entryId;
        }

        _statusLabel.Text =
            $"{entryName}\n" +
            $"Estimated nearby horde: {_tacticalRadar?.EstimatedNearbyHordeUnits ?? 0} units";
    }

    public static PointLineData ConvertNodesToPointLineData(IReadOnlyList<CampaignNode> nodes)
        => ConvertNodesToPointLineData(nodes, -1);

    private static PointLineData ConvertNodesToPointLineData(
        IReadOnlyList<CampaignNode> nodes,
        int focusedNodeId)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (nodes.Count == 0)
            throw new ArgumentException("At least one campaign node is required.", nameof(nodes));

        int minimumX = int.MaxValue;
        int maximumX = int.MinValue;
        int minimumY = int.MaxValue;
        int maximumY = int.MinValue;
        foreach (CampaignNode node in nodes)
        {
            minimumX = Math.Min(minimumX, node.MapPosition.X);
            maximumX = Math.Max(maximumX, node.MapPosition.X);
            minimumY = Math.Min(minimumY, node.MapPosition.Y);
            maximumY = Math.Max(maximumY, node.MapPosition.Y);
        }

        float centerX = (minimumX + maximumX) * 0.5f;
        float centerY = (minimumY + maximumY) * 0.5f;
        var pointEntries = new List<GraphPoint>(nodes.Count);
        var nodeIndices = new Dictionary<int, int>(nodes.Count);
        var positions = new Dictionary<int, Vector2>(nodes.Count);
        var lineEntries = new List<GraphLine>();

        for (int index = 0; index < nodes.Count; index++)
        {
            CampaignNode node = nodes[index];
            Vector2 position = new(
                (node.MapPosition.X - centerX) * MapScale,
                (node.MapPosition.Y - centerY) * MapScale);
            Color color = node.IsCompleted
                ? CompletedNodeColor
                : !node.IsUnlocked
                    ? LockedNodeColor
                    : node.Id == focusedNodeId
                        ? Colors.White
                        : node.BossColor;
            float size = node.Id == focusedNodeId
                ? 1.0f
                : node.IsUnlocked && !node.IsCompleted ? 0.8f : 0.58f;

            pointEntries.Add(new GraphPoint(position, color, size));
            nodeIndices.Add(node.Id, index);
            positions.Add(node.Id, position);
        }

        var existingEdges = new HashSet<(int, int)>();
        foreach (CampaignNode node in nodes)
        {
            foreach (int connectionId in node.Connections)
            {
                if (!nodeIndices.TryGetValue(connectionId, out int targetIndex))
                {
                    GD.PushWarning(
                        $"Campaign node {node.Id} references absent node {connectionId}; edge skipped.");
                    continue;
                }

                (int, int) edge = node.Id < connectionId
                    ? (node.Id, connectionId)
                    : (connectionId, node.Id);
                if (!existingEdges.Add(edge))
                    continue;

                CampaignNode targetNode = nodes[targetIndex];
                bool currentRoute =
                    node.Id == CampaignManager.Instance?.CurrentNodeId ||
                    connectionId == CampaignManager.Instance?.CurrentNodeId ||
                    (node.IsCompleted && targetNode.IsUnlocked) ||
                    (targetNode.IsCompleted && node.IsUnlocked);
                lineEntries.Add(new GraphLine(
                    nodeIndices[node.Id],
                    targetIndex,
                    currentRoute ? ActiveNodeColor : ConnectionColor,
                    currentRoute ? 0.22f : 0.07f));
            }
        }

        string generatedPath = $"user://campaign_graph_{Guid.NewGuid():N}.json";
        try
        {
            string json = JsonSerializer.Serialize(new GraphDocument
            {
                Points = pointEntries,
                Lines = lineEntries
            });
            using Godot.FileAccess file = Godot.FileAccess.Open(
                generatedPath, Godot.FileAccess.ModeFlags.Write)
                ?? throw new IOException($"Could not create generated campaign graph '{generatedPath}'.");
            file.StoreString(json);
            file.Flush();
            return PointLineData.Load(generatedPath, 0.5f, 0.07f);
        }
        finally
        {
            string absolutePath = ProjectSettings.GlobalizePath(generatedPath);
            if (File.Exists(absolutePath))
                File.Delete(absolutePath);
        }
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton mouseButton ||
            !mouseButton.Pressed ||
            mouseButton.ButtonIndex != MouseButton.Left ||
            _camera is null ||
            _nodesContainer is null)
        {
            return;
        }

        Vector3 rayOrigin = _camera.ProjectRayOrigin(mouseButton.Position);
        Vector3 rayDirection = _camera.ProjectRayNormal(mouseButton.Position);
        float denominator = rayDirection.Dot(Vector3.Up);
        if (Mathf.Abs(denominator) < 0.0001f)
            return;

        float distance = -rayOrigin.Y / denominator;
        if (distance < 0.0f)
            return;

        Vector3 localPosition = _nodesContainer.ToLocal(rayOrigin + rayDirection * distance);
        int nearestId = -1;
        float nearestDistanceSquared = NodeHitRadius * NodeHitRadius;
        foreach ((int nodeId, Vector2 nodePosition) in _nodePositions)
        {
            float distanceSquared = new Vector2(localPosition.X, localPosition.Y)
                .DistanceSquaredTo(nodePosition);
            if (distanceSquared < nearestDistanceSquared)
            {
                nearestDistanceSquared = distanceSquared;
                nearestId = nodeId;
            }
        }

        if (nearestId >= 0)
        {
            _focusedNodeId = nearestId;
            SelectNode(nearestId);
        }
    }

    private void MoveNodeFocus(int direction)
    {
        if (_campaignManager is null || _campaignManager.Nodes.Count == 0)
            return;

        List<CampaignNode> nodes = GetCampaignNodes().ToList();
        int currentIndex = nodes.FindIndex(node => node.Id == _focusedNodeId);
        if (currentIndex < 0)
            currentIndex = 0;

        int nextIndex = (currentIndex + direction + nodes.Count) % nodes.Count;
        _focusedNodeId = nodes[nextIndex].Id;
        RefreshGraph();
    }

    private IReadOnlyList<CampaignNode> GetCampaignNodes()
    {
        var nodes = new List<CampaignNode>(_campaignManager!.Nodes.Count);
        foreach (CampaignNode node in _campaignManager.Nodes.Values)
            nodes.Add(node);
        nodes.Sort(static (left, right) => left.Id.CompareTo(right.Id));
        _nodePositions.Clear();

        int minX = int.MaxValue;
        int maxX = int.MinValue;
        int minY = int.MaxValue;
        int maxY = int.MinValue;
        foreach (CampaignNode node in nodes)
        {
            minX = Math.Min(minX, node.MapPosition.X);
            maxX = Math.Max(maxX, node.MapPosition.X);
            minY = Math.Min(minY, node.MapPosition.Y);
            maxY = Math.Max(maxY, node.MapPosition.Y);
        }

        float centerX = (minX + maxX) * 0.5f;
        float centerY = (minY + maxY) * 0.5f;
        foreach (CampaignNode node in nodes)
        {
            _nodePositions[node.Id] = new Vector2(
                (node.MapPosition.X - centerX) * MapScale,
                (node.MapPosition.Y - centerY) * MapScale);
        }

        return nodes;
    }

    private sealed class GraphDocument
    {
        [JsonPropertyName("points")]
        public List<GraphPoint> Points { get; init; } = new();

        [JsonPropertyName("lines")]
        public List<GraphLine> Lines { get; init; } = new();
    }

    private sealed class GraphPoint
    {
        public GraphPoint(Vector2 position, Color color, float size)
        {
            Pos = new[] { position.X, position.Y, 0.0f };
            Color = ToHtmlColor(color);
            Size = size;
        }

        [JsonPropertyName("pos")]
        public float[] Pos { get; }

        [JsonPropertyName("color")]
        public string Color { get; }

        [JsonPropertyName("size")]
        public float Size { get; }
    }

    private sealed class GraphLine
    {
        public GraphLine(int from, int to, Color color, float thickness)
        {
            From = from;
            To = to;
            Color = ToHtmlColor(color);
            Thickness = thickness;
        }

        [JsonPropertyName("from")]
        public int From { get; }

        [JsonPropertyName("to")]
        public int To { get; }

        [JsonPropertyName("color")]
        public string Color { get; }

        [JsonPropertyName("thickness")]
        public float Thickness { get; }
    }

    private static string ToHtmlColor(Color color)
    {
        string html = color.ToHtml();
        return html.StartsWith("#", StringComparison.Ordinal) ? html : $"#{html}";
    }
}
