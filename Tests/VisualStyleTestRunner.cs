using Godot;

namespace ConquerOfDarkness;

public partial class VisualStyleTestRunner : Node
{
    private int _failures;

    public override void _Ready()
    {
        var scene = new Node3D { Name = "StyleTestScene" };
        var camera = new Camera3D { Name = "Camera3D", Position = new Vector3(0.0f, 0.0f, 4.0f), Current = true };
        var light = new DirectionalLight3D { Name = "DirectionalLight3D" };
        var mesh = new MeshInstance3D { Name = "Mesh", Mesh = new SphereMesh() };
        scene.AddChild(camera);
        scene.AddChild(light);
        scene.AddChild(mesh);
        AddChild(scene);

        AnaglyphOverlay anaglyph = GetNode<AnaglyphOverlay>("/root/AnaglyphOverlay");
        bool originalDisable3D = GetViewport().Disable3D;
        anaglyph._UnhandledInput(new InputEventKey
        {
            Keycode = Key.F10,
            Pressed = true
        });
        Assert(anaglyph.IsEnabled, "F10 key-down did not enable the anaglyph overlay.");
        Assert(GetViewport().Disable3D, "Stereo mode did not disable the redundant main 3D render.");
        anaglyph._UnhandledInput(new InputEventKey
        {
            Keycode = Key.F10,
            Pressed = true,
            Echo = true
        });
        Assert(anaglyph.IsEnabled, "F10 key repeat incorrectly toggled the anaglyph overlay.");
        anaglyph._UnhandledInput(new InputEventKey
        {
            Keycode = Key.F10,
            Pressed = true
        });
        Assert(!anaglyph.IsEnabled, "A second F10 key-down did not disable the anaglyph overlay.");
        Assert(
            GetViewport().Disable3D == originalDisable3D,
            "Disabling stereo mode did not restore the main viewport's 3D setting.");

        StyleManager manager = GetNode<StyleManager>("/root/StyleManager");
        PixelArtRenderer renderer = GetNode<PixelArtRenderer>("/root/PixelArtRenderer");
        manager.ApplyStyle(Style.PixelArt);
        Assert(mesh.MaterialOverride is ShaderMaterial, "Pixel-art style did not apply a shader.");
        Assert(renderer.IsEnabled, "Pixel-art mode did not enable the low-resolution renderer.");
        manager.ApplyStyle(Style.CellShade);
        Assert(mesh.MaterialOverride is ShaderMaterial, "Cell-shade style did not apply a shader.");
        Assert(!renderer.IsEnabled, "Cell-shade mode did not disable pixel rendering.");
        manager.ApplyStyle(Style.LowPoly);
        Assert(mesh.MaterialOverride is ShaderMaterial, "Low-poly style did not apply a shader.");
        Assert(!renderer.IsEnabled, "Low-poly mode did not disable pixel rendering.");
        Assert(manager.CurrentStyle == Style.LowPoly, "The current visual style was not recorded.");

        GD.Print($"Visual style tests: {(_failures == 0 ? "PASS" : "FAIL")}; styles=3.");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Assert(bool condition, string message)
    {
        if (condition)
            return;

        _failures++;
        GD.PushError(message);
    }
}
