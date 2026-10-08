using Godot;
using ConquerOfDarkness;

namespace Sinerys.Vision.Progression.Effects;

[GlobalClass]
public partial class SpeedEffect : MutagenEffect
{
    private CpuParticles3D? _trail;

    protected override string GetMutagenId() => "mutagen_speed";

    protected override void OnApply()
    {
        float subMutagenSpeed = GetModifier("speedMultiplier", 1.0f);
        Player.SetMutagenMoveSpeedMultiplier(Level.SpeedMultiplier * subMutagenSpeed);
        _trail = new CpuParticles3D
        {
            Name = "MutagenSpeedTrail",
            Position = new Vector3(0.0f, 0.55f, 0.0f),
            Amount = 10,
            Lifetime = 0.35f,
            Emitting = true,
            Direction = Vector3.Down,
            Spread = 30.0f,
            InitialVelocityMin = 0.2f,
            InitialVelocityMax = 0.8f,
            Gravity = new Vector3(0.0f, -0.25f, 0.0f),
            Mesh = new SphereMesh { Radius = 0.035f, Height = 0.07f },
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                AlbedoColor = new Color(0.2f, 0.85f, 1.0f, 0.75f),
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha
            }
        };
        Player.AddChild(_trail);
    }

    protected override void OnRemove()
    {
        Player.SetMutagenMoveSpeedMultiplier(1.0f);
        if (_trail is not null && GodotObject.IsInstanceValid(_trail))
            _trail.QueueFree();
        _trail = null;
    }
}
