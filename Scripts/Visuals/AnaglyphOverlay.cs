using System;
using Godot;

namespace ConquerOfDarkness;

public partial class AnaglyphOverlay : CanvasLayer
{
    private const string ShaderPath = "res://Shaders/Anaglyph3D.gdshader";

    private SubViewport? _leftEyeViewport;
    private SubViewport? _rightEyeViewport;
    private Camera3D? _leftEyeCamera;
    private Camera3D? _rightEyeCamera;
    private ColorRect? _overlay;
    private Viewport? _mainViewport;
    private bool _mainViewportDisable3D;
    private bool _mainViewportStateCaptured;

    [Export(PropertyHint.Range, "0.0,0.12,0.001")]
    public float EyeSeparation { get; private set; } = 0.064f;

    [Export]
    public int CanvasLayerIndex { get; set; } = -2;

    public bool IsEnabled { get; private set; }

    public override void _Ready()
    {
        ProcessMode = Node.ProcessModeEnum.Always;
        ProcessPriority = 100;

        if (!float.IsFinite(EyeSeparation) || EyeSeparation < 0.0f || EyeSeparation > 0.12f)
        {
            throw new InvalidOperationException(
                $"{nameof(EyeSeparation)} must be between 0 and 0.12 world units.");
        }

        Layer = CanvasLayerIndex;
        _mainViewport = GetViewport();

        Shader shader = GD.Load<Shader>(ShaderPath)
            ?? throw new InvalidOperationException($"Could not load anaglyph shader '{ShaderPath}'.");
        var material = new ShaderMaterial { Shader = shader };

        _leftEyeViewport = CreateEyeViewport("LeftEyeViewport");
        _rightEyeViewport = CreateEyeViewport("RightEyeViewport");
        _leftEyeCamera = CreateEyeCamera("LeftEyeCamera", _leftEyeViewport);
        _rightEyeCamera = CreateEyeCamera("RightEyeCamera", _rightEyeViewport);

        material.SetShaderParameter("left_eye_texture", _leftEyeViewport.GetTexture());
        material.SetShaderParameter("right_eye_texture", _rightEyeViewport.GetTexture());

        _overlay = new ColorRect
        {
            Name = "AnaglyphDisplay",
            Color = Colors.White,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = material,
            Visible = false
        };
        AddChild(_overlay);
        SetProcess(false);
    }

    public override void _ExitTree()
    {
        RestoreMainViewport();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key ||
            key.Keycode != Key.F10)
        {
            return;
        }

        SetEnabled(!IsEnabled);
        GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        if (IsEnabled)
            UpdateEnabledState();
    }

    public void SetEnabled(bool enabled)
    {
        IsEnabled = enabled;
        Visible = enabled;
        SetProcess(enabled);

        if (enabled)
        {
            UpdateEnabledState();
            GD.Print("[Anaglyph] Estéreo rojo/cian activado. F10 para desactivar.");
        }
        else
        {
            SetEyeViewportsRendering(false);
            RestoreMainViewport();
            if (_overlay is not null)
                _overlay.Visible = false;
            GD.Print("[Anaglyph] Estéreo rojo/cian desactivado.");
        }
    }

    private void UpdateEnabledState()
    {
        if (_mainViewport is null ||
            _leftEyeViewport is null ||
            _rightEyeViewport is null ||
            _leftEyeCamera is null ||
            _rightEyeCamera is null ||
            _overlay is null)
        {
            return;
        }

        Camera3D? sourceCamera = _mainViewport.GetCamera3D();
        if (sourceCamera is null || !GodotObject.IsInstanceValid(sourceCamera))
        {
            _overlay.Visible = false;
            SetEyeViewportsRendering(false);
            RestoreMainViewport();
            return;
        }

        Vector2 visibleSize = _mainViewport.GetVisibleRect().Size;
        var viewportSize = new Vector2I((int)visibleSize.X, (int)visibleSize.Y);
        if (viewportSize.X >= 2 && viewportSize.Y >= 2)
        {
            _leftEyeViewport.Size = viewportSize;
            _rightEyeViewport.Size = viewportSize;
        }

        World3D world = sourceCamera.GetWorld3D();
        _leftEyeViewport.World3D = world;
        _rightEyeViewport.World3D = world;
        CopyCameraSettings(sourceCamera, _leftEyeCamera);
        CopyCameraSettings(sourceCamera, _rightEyeCamera);

        Vector3 eyeAxis = sourceCamera.GlobalBasis.X.Normalized();
        Vector3 halfSeparation = eyeAxis * (EyeSeparation * 0.5f);
        _leftEyeCamera.GlobalPosition = sourceCamera.GlobalPosition - halfSeparation;
        _rightEyeCamera.GlobalPosition = sourceCamera.GlobalPosition + halfSeparation;

        SetEyeViewportsRendering(true);
        _overlay.Visible = true;

        if (!_mainViewportStateCaptured)
        {
            _mainViewportDisable3D = _mainViewport.Disable3D;
            _mainViewportStateCaptured = true;
        }

        _mainViewport.Disable3D = true;
    }

    private void RestoreMainViewport()
    {
        if (!_mainViewportStateCaptured || _mainViewport is null ||
            !GodotObject.IsInstanceValid(_mainViewport))
        {
            return;
        }

        _mainViewport.Disable3D = _mainViewportDisable3D;
        _mainViewportStateCaptured = false;
    }

    private void SetEyeViewportsRendering(bool enabled)
    {
        if (_leftEyeViewport is null || _rightEyeViewport is null)
            return;

        SubViewport.UpdateMode mode = enabled
            ? SubViewport.UpdateMode.Always
            : SubViewport.UpdateMode.Disabled;
        _leftEyeViewport.RenderTargetUpdateMode = mode;
        _rightEyeViewport.RenderTargetUpdateMode = mode;
    }

    private SubViewport CreateEyeViewport(string nodeName)
    {
        var viewport = new SubViewport
        {
            Name = nodeName,
            Size = new Vector2I(2, 2),
            Msaa3D = GetViewport().Msaa3D,
            UseTaa = GetViewport().UseTaa,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
        };
        AddChild(viewport);
        return viewport;
    }

    private static Camera3D CreateEyeCamera(string nodeName, SubViewport viewport)
    {
        var camera = new Camera3D { Name = nodeName };
        viewport.AddChild(camera);
        camera.MakeCurrent();
        return camera;
    }

    private static void CopyCameraSettings(Camera3D source, Camera3D target)
    {
        target.GlobalTransform = source.GlobalTransform;
        target.Projection = source.Projection;
        target.Fov = source.Fov;
        target.Size = source.Size;
        target.Near = source.Near;
        target.Far = source.Far;
        target.KeepAspect = source.KeepAspect;
        target.HOffset = source.HOffset;
        target.VOffset = source.VOffset;
        target.FrustumOffset = source.FrustumOffset;
        target.CullMask = source.CullMask;
        target.Environment = source.Environment;
        target.Attributes = source.Attributes;
        target.Compositor = source.Compositor;
        target.DopplerTracking = source.DopplerTracking;
    }
}
