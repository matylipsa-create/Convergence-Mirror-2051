using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class SynerisSpawnCatalog : Resource
{
    [Export]
    public Godot.Collections.Array<SynerisSpawnDefinition> Definitions { get; set; } = new();
}
