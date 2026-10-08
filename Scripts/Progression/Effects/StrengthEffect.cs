using Godot;
using ConquerOfDarkness;

namespace Sinerys.Vision.Progression.Effects;

[GlobalClass]
public partial class StrengthEffect : MutagenEffect
{
    private OmniLight3D? _veinGlow;

    protected override string GetMutagenId() => "mutagen_strength";

    protected override void OnApply()
    {
        Player.SetMutagenDamageMultiplier(Level.DamageMultiplier);
        _veinGlow = new OmniLight3D
        {
            Name = "MutagenStrengthGlow",
            Position = new Vector3(0.0f, 1.0f, 0.0f),
            LightColor = new Color(0.9f, 0.08f, 0.04f),
            LightEnergy = 0.7f,
            OmniRange = 2.5f,
            ShadowEnabled = false
        };
        Player.AddChild(_veinGlow);
    }

    protected override void OnRemove()
    {
        Player.SetMutagenDamageMultiplier(1.0f);
        if (_veinGlow is not null && GodotObject.IsInstanceValid(_veinGlow))
            _veinGlow.QueueFree();
        _veinGlow = null;
    }
}
