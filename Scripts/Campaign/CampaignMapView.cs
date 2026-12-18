using Godot;
using System.Linq;

namespace Sinerys.Vision.Campaign
{
    public partial class CampaignMapView : Node2D
    {
        private Camera2D _camera = null!;
        private Node2D _nodesContainer = null!;
        private Node2D _connectionsContainer = null!;
        private CanvasLayer _uiLayer = null!;
        private Godot.Collections.Dictionary<int, Sprite2D> _nodeSprites = new();
        private Sprite2D? _selectedSprite;
        private Label _infoLabel = null!;
        private CampaignManager? _campaignManager;

        private const float NodeRadius = 30.0f;

        public override void _Ready()
        {
            _camera = new Camera2D { Enabled = true };
            AddChild(_camera);

            _connectionsContainer = new Node2D();
            AddChild(_connectionsContainer);

            _nodesContainer = new Node2D();
            AddChild(_nodesContainer);

            _uiLayer = new CanvasLayer();
            AddChild(_uiLayer);
            _infoLabel = new Label
            {
                Position = new Vector2(20, 20),
                Size = new Vector2(400, 80),
                Text = "Campaign Map — Select a node"
            };
            _uiLayer.AddChild(_infoLabel);

            _campaignManager = CampaignManager.Instance;
            if (_campaignManager == null)
            {
                GD.PushError("[CampaignMapView] CampaignManager is not available.");
                return;
            }

            _campaignManager.MapReady += OnMapReady;
            _campaignManager.CampaignMapUpdated += OnMapReady;
            if (_campaignManager.Nodes.Count > 0)
                OnMapReady();
        }

        public override void _ExitTree()
        {
            if (_campaignManager is not null &&
                GodotObject.IsInstanceValid(_campaignManager))
            {
                _campaignManager.MapReady -= OnMapReady;
                _campaignManager.CampaignMapUpdated -= OnMapReady;
            }

            _campaignManager = null;
        }

        private void OnMapReady()
        {
            RenderNodes();
            RenderConnections();
            FitCameraToNodes();
        }

        private void RenderNodes()
        {
            foreach (Node child in _nodesContainer.GetChildren())
                child.QueueFree();
            _nodeSprites.Clear();

            foreach (var (id, node) in CampaignManager.Instance.Nodes)
            {
                var pos = new Vector2(node.MapPosition.X, node.MapPosition.Y);
                var sprite = new Sprite2D();
                var tex = CreateNodeTexture(node.Type, node.IsUnlocked, node.IsCompleted);
                sprite.Texture = tex;
                sprite.Position = pos;
                sprite.Scale = new Vector2(0.5f, 0.5f);
                _nodesContainer.AddChild(sprite);
                _nodeSprites[id] = sprite;
            }
        }

        private void RenderConnections()
        {
            foreach (Node child in _connectionsContainer.GetChildren())
                child.QueueFree();

            foreach (var (id, node) in CampaignManager.Instance.Nodes)
            {
                var fromPos = new Vector2(node.MapPosition.X, node.MapPosition.Y);
                foreach (var connId in node.Connections)
                {
                    if (!CampaignManager.Instance.Nodes.TryGetValue(connId, out var connNode)) continue;
                    var toPos = new Vector2(connNode.MapPosition.X, connNode.MapPosition.Y);
                    var connectionLine = new Line2D
                    {
                        Width = 3,
                        DefaultColor = new Color(0.4f, 0.5f, 0.8f, 0.6f)
                    };
                    connectionLine.AddPoint(fromPos);
                    connectionLine.AddPoint(toPos);
                    _connectionsContainer.AddChild(connectionLine);
                }
            }
        }

        private void FitCameraToNodes()
        {
            if (CampaignManager.Instance.Nodes.Count == 0)
                return;

            var nodes = CampaignManager.Instance.Nodes.Values;
            var minX = nodes.Min(node => node.MapPosition.X);
            var maxX = nodes.Max(node => node.MapPosition.X);
            var minY = nodes.Min(node => node.MapPosition.Y);
            var maxY = nodes.Max(node => node.MapPosition.Y);
            var graphSize = new Vector2(Mathf.Max(1, maxX - minX), Mathf.Max(1, maxY - minY));
            var viewportSize = GetViewportRect().Size;
            var zoom = Mathf.Min(viewportSize.X / graphSize.X, viewportSize.Y / graphSize.Y) / 1.2f;

            _camera.Position = new Vector2((minX + maxX) / 2.0f, (minY + maxY) / 2.0f);
            _camera.Zoom = new Vector2(zoom, zoom);
        }

        private ImageTexture CreateNodeTexture(CampaignNodeType type, bool unlocked, bool completed)
        {
            var image = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
            Color baseColor = type switch
            {
                CampaignNodeType.Start => new Color(0.1f, 0.85f, 0.25f),
                CampaignNodeType.Boss => new Color(0.9f, 0.2f, 0.2f),
                CampaignNodeType.VehicleBonus => new Color(0.2f, 0.8f, 0.4f),
                CampaignNodeType.InterdimensionalRun => new Color(0.3f, 0.6f, 0.9f),
                CampaignNodeType.Story => new Color(0.8f, 0.7f, 0.2f),
                CampaignNodeType.Event => new Color(0.95f, 0.8f, 0.2f),
                CampaignNodeType.Shop => new Color(0.2f, 0.8f, 0.85f),
                CampaignNodeType.Camp => new Color(0.2f, 0.65f, 0.3f),
                CampaignNodeType.Breach => new Color(0.85f, 0.2f, 0.8f),
                CampaignNodeType.Bonus => new Color(1.0f, 0.6f, 0.15f),
                CampaignNodeType.Hub => new Color(0.6f, 0.6f, 0.6f),
                _ => new Color(0.3f, 0.5f, 0.9f)
            };
            if (completed) baseColor = baseColor.Darkened(0.4f);
            if (!unlocked) baseColor = new Color(0.2f, 0.2f, 0.3f);

            image.Fill(new Color(0, 0, 0, 0));
            var center = new Vector2I(32, 32);
            int radius = 28;
            for (int x = 0; x < 64; x++)
            {
                for (int y = 0; y < 64; y++)
                {
                    var dist = new Vector2(x - center.X, y - center.Y).Length();
                    if (dist <= radius)
                        image.SetPixel(x, y, baseColor);
                    else if (dist <= radius + 2)
                        image.SetPixel(x, y, baseColor.Darkened(0.5f));
                }
            }
            return ImageTexture.CreateFromImage(image);
        }

        public override void _Input(InputEvent @event)
        {
            if (@event is InputEventMouseButton mouse && mouse.Pressed && mouse.ButtonIndex == MouseButton.Left)
            {
                var worldPos = GetGlobalMousePosition();
                foreach (var (id, sprite) in _nodeSprites)
                {
                    if (worldPos.DistanceTo(sprite.Position) < NodeRadius)
                    {
                        var node = CampaignManager.Instance.GetNode(id);
                        if (node != null && node.IsUnlocked && !node.IsCompleted)
                        {
                            _selectedSprite = sprite;
                            _infoLabel.Text = $"{node.Name}\nType: {node.Type}";
                            CampaignManager.Instance.SelectNode(id);
                        }
                        break;
                    }
                }
            }
        }
    }
}
