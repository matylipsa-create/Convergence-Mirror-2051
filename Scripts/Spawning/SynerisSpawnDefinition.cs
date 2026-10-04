using Godot;

namespace ConquerOfDarkness;

public enum SynerisSpawnCategory
{
    StandardEnemy,
    MiniBoss,
    Vehicle,
    Drone
}

[GlobalClass]
public partial class SynerisSpawnDefinition : Resource
{
    [Export(PropertyHint.File, "*.tscn")]
    public string ScenePath { get; set; } = string.Empty;

    [Export]
    public SynerisSpawnCategory Category { get; set; }

    [Export(PropertyHint.Range, "0.0,1.0,0.01")]
    public float MinimumTension { get; set; }

    [Export(PropertyHint.Range, "0.01,100.0,0.01")]
    public float Weight { get; set; } = 1.0f;

    [Export(PropertyHint.Range, "1,1000,1")]
    public int MaximumAlive { get; set; } = 1;

    [Export]
    public MobileUnitProfile? UnitProfile { get; set; }
}
