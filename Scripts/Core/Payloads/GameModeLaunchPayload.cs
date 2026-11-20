using System;

namespace Sinerys.Vision.Core.Payloads;

public enum GameModeLaunch
{
    Campaign,
    Horde,
    PvPvE,
    SSAlluvion
}

public sealed class GameModeLaunchPayload
{
    public int SchemaVersion { get; set; } = 1;
    public GameModeLaunch Mode { get; set; }
    public int Difficulty { get; set; } = 1;

    public void Validate()
    {
        if (SchemaVersion != 1)
            throw new ArgumentOutOfRangeException(nameof(SchemaVersion));
        if (!Enum.IsDefined(Mode))
            throw new ArgumentOutOfRangeException(nameof(Mode));
        if (Difficulty is < 1 or > 3)
            throw new ArgumentOutOfRangeException(nameof(Difficulty));
    }
}
