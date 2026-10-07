using Godot;

namespace ConquerOfDarkness;

public partial class FourthWallTestRunner : Node
{
    private int _failures;
    private int _bloodSignals;
    private int _audioSignals;

    public override void _Ready()
    {
        Shader? mantisShader = GD.Load<Shader>("res://Shaders/mantis_vision.gdshader");
        Shader? depthShader = GD.Load<Shader>("res://Shaders/mantis_vision_post_process.gdshader");
        Shader? bloodShader = GD.Load<Shader>("res://Shaders/blood_overlay.gdshader");
        Assert(mantisShader is not null, "The HUD Mantis shader did not load.");
        Assert(depthShader is not null, "The spatial Mantis post-process shader did not load.");
        Assert(bloodShader is not null, "The blood overlay shader did not load.");

        var fourthWall = GetNode<FourthWallSystem>("/root/FourthWall");
        fourthWall.BloodSplatter += OnBloodSplatter;
        fourthWall.AudioDistortion += OnAudioDistortion;
        fourthWall.OnPlayerDamaged(50.0f, new Vector2(320.0f, 180.0f));
        Assert(Mathf.IsEqualApprox(fourthWall.BloodAmount, 0.5f), "Blood amount was not applied.");
        Assert(_bloodSignals == 1, "Blood splatter signal was not emitted.");
        Assert(_audioSignals == 1, "Audio distortion signal was not emitted.");
        Assert(
            GetNode<ColorRect>("/root/FourthWall/FourthWallOverlay/BloodOverlay").Material is ShaderMaterial,
            "Blood overlay has no shader material.");

        fourthWall.SetDangerLevel(0.8f);
        Assert(Mathf.IsEqualApprox(fourthWall.CurrentDangerLevel, 0.8f), "Danger level was not clamped/set.");
        fourthWall.SetDangerLevel(5.0f);
        Assert(Mathf.IsEqualApprox(fourthWall.CurrentDangerLevel, 1.0f), "Danger level did not clamp to 1.");

        GD.Print($"Fourth-wall and shader tests: {(_failures == 0 ? "PASS" : "FAIL")}; cases=8.");
        fourthWall.BloodSplatter -= OnBloodSplatter;
        fourthWall.AudioDistortion -= OnAudioDistortion;
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void OnBloodSplatter(Vector2 position, float amount)
    {
        _bloodSignals++;
        Assert(Mathf.IsEqualApprox(position.X, 320.0f), "Blood signal screen position changed.");
        Assert(Mathf.IsEqualApprox(amount, 0.5f), "Blood signal amount changed.");
    }

    private void OnAudioDistortion(float intensity)
    {
        _audioSignals++;
        Assert(Mathf.IsEqualApprox(intensity, 0.5f), "Audio distortion intensity changed.");
    }

    private void Assert(bool condition, string message)
    {
        if (!condition)
        {
            _failures++;
            GD.PushError(message);
        }
    }
}
