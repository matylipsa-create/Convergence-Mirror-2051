using System;
using Godot;

namespace Sinerys.Vision.Modes.Horde;

[GlobalClass]
public partial class UberHordeScalingSystem : Node
{
    [Export(PropertyHint.Range, "0,1000,1")]
    public int CurrentWave { get; set; }

    public float GetAggressivenessMultiplier()
    {
        ValidateWave();
        int blocksOf50 = CurrentWave / 50;
        return 1.0f + (blocksOf50 * 0.015f);
    }

    public bool IsUberJineteWave()
    {
        ValidateWave();
        return CurrentWave >= 200 && CurrentWave % 200 == 0;
    }

    public bool IsUberOmmniosWave()
    {
        ValidateWave();
        return CurrentWave >= HordeModeController.MaximumWave;
    }

    private void ValidateWave()
    {
        if (CurrentWave < 0 || CurrentWave > HordeModeController.MaximumWave)
            throw new ArgumentOutOfRangeException(
                nameof(CurrentWave),
                CurrentWave,
                $"Wave must be between 0 and {HordeModeController.MaximumWave}.");
    }
}
