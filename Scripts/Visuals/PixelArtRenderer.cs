using Godot;

namespace ConquerOfDarkness;

public partial class PixelArtRenderer : CanvasLayer
{
    private static readonly Vector2I InternalResolution = new(480, 270);

    private SubViewport? _subViewport;
    private Camera3D? _sourceCamera;
    private Camera3D? _pixelCamera;
    private bool _enabled;

    [Export]
    public int CanvasLayerIndex { get; set; } = -1;

    public bool IsEnabled => _enabled;

    public override void _Ready()
    {
        Layer = CanvasLayerIndex;
        _subViewport = new SubViewport
        {
            Name = "PixelArtViewport",
            Size = InternalResolution,
            Msaa3D = Viewport.Msaa.Disabled,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always
        };
        AddChild(_subViewport);

        var display = new TextureRect
        {
            Name = "PixelArtDisplay",
            Texture = _subViewport.GetTexture(),
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Visible = false
        };
        AddChild(display);
        SetProcess(false);
        GetTree().SceneChanged += OnSceneChanged;
        BindCurrentWorldAndCamera();
    }

    public override void _ExitTree()
    {
        GetTree().SceneChanged -= OnSceneChanged;
    }

    public void SetEnabled(bool enabled)
    {
        _enabled = enabled;
        Visible = enabled;
        if (enabled)
            BindCurrentWorldAndCamera();
        SetProcess(enabled);
    }

    public override void _Process(double delta)
    {
        if (!_enabled)
            return;

        if (_sourceCamera is null || !GodotObject.IsInstanceValid(_sourceCamera))
            BindCurrentWorldAndCamera();

        if (_sourceCamera is null || _pixelCamera is null)
            return;

        _pixelCamera.GlobalTransform = _sourceCamera.GlobalTransform;
        _pixelCamera.Projection = _sourceCamera.Projection;
        _pixelCamera.Fov = _sourceCamera.Fov;
        _pixelCamera.Size = _sourceCamera.Size;
        _pixelCamera.Near = _sourceCamera.Near;
        _pixelCamera.Far = _sourceCamera.Far;
        _pixelCamera.KeepAspect = _sourceCamera.KeepAspect;
        _pixelCamera.HOffset = _sourceCamera.HOffset;
        _pixelCamera.VOffset = _sourceCamera.VOffset;
    }

    private void OnSceneChanged()
    {
        BindCurrentWorldAndCamera();
    }

    private void BindCurrentWorldAndCamera()
    {
        if (_subViewport is null)
            return;

        _sourceCamera = GetViewport().GetCamera3D();
        if (_sourceCamera is null)
            return;

        _subViewport.World3D = _sourceCamera.GetWorld3D();
        if (_pixelCamera is null || !GodotObject.IsInstanceValid(_pixelCamera))
        {
            _pixelCamera = new Camera3D { Name = "PixelArtCamera" };
            _subViewport.AddChild(_pixelCamera);
        }

        _pixelCamera.GlobalTransform = _sourceCamera.GlobalTransform;
        _pixelCamera.Projection = _sourceCamera.Projection;
        _pixelCamera.Fov = _sourceCamera.Fov;
        _pixelCamera.Size = _sourceCamera.Size;
        _pixelCamera.Near = _sourceCamera.Near;
        _pixelCamera.Far = _sourceCamera.Far;
        _pixelCamera.KeepAspect = _sourceCamera.KeepAspect;
        _pixelCamera.MakeCurrent();
    }
}
