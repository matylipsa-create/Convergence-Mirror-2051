using System;
using ConquerOfDarkness;
using Convergence.Core;
using Godot;

namespace Sinerys.Tests;

public partial class EnemyCatalogLoaderTestRunner : Node
{
    public override void _Ready()
    {
        try
        {
            EnemyCatalogLoader loader = AIOrchestrator.Instance
                ?.GetNode<EnemyCatalogLoader>("EnemyCatalogLoader")
                ?? throw new InvalidOperationException("EnemyCatalogLoader was not registered.");

            if (loader.LoadedCount != 36)
                throw new InvalidOperationException(
                    $"Expected 36 supplied enemy records, found {loader.LoadedCount}.");

            EnemyData honeycombStalker = loader.GetEnemy("CH-01")
                ?? throw new InvalidOperationException("Enemy CH-01 was not loaded.");
            if (honeycombStalker.Health != 120 ||
                honeycombStalker.Weakness != "Magenta" ||
                honeycombStalker.Blood != "#00FF88" ||
                honeycombStalker.Spawn != "Abandoned Buildings" ||
                honeycombStalker.Drops.Items.Length != 2)
            {
                throw new InvalidOperationException("Enemy CH-01 template fields were not mapped correctly.");
            }

            GD.Print($"Enemy catalog test passed: {loader.LoadedCount} records; CH-01 fields validated.");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"Enemy catalog test failed: {exception}");
            GetTree().Quit(1);
        }
    }
}
