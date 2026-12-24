using System;

namespace ConquerOfDarkness.Contracts;

public static class BooleanAtlasMasks
{
	public const int CharacterIdShift = 16;
	public const int SystemIdShift = 8;
	public const int PlayerMetaShift = 0;

	public const uint CharacterIdWordMask = 0xFFFF0000u;
	public const uint SystemIdWordMask = 0x0000FF00u;
	public const uint PlayerMetaWordMask = 0x000000FFu;

	public const byte HpCritLatch = 1 << 0;
	public const byte HpSurge30In10Seconds = 1 << 1;
	public const byte ComboWindowExtended = 1 << 2;
	public const byte AegisSecondWind = 1 << 3;
	public const byte LastHitTrophy = 1 << 4;
	public const byte HudOverdriveSync = 1 << 5;
	public const byte IsFase2 = 1 << 6;
	public const byte RowReady = 1 << 7;

	public const byte AllFlagsMask = byte.MaxValue;

	public static ushort GetCharacterId(uint stateWord) =>
		(ushort)((stateWord & CharacterIdWordMask) >> CharacterIdShift);

	public static byte GetSystemId(uint stateWord) =>
		(byte)((stateWord & SystemIdWordMask) >> SystemIdShift);

	public static byte GetPlayerMetaFlags(uint stateWord) =>
		(byte)((stateWord & PlayerMetaWordMask) >> PlayerMetaShift);

	public static bool IsSet(uint stateWord, byte flagMask) =>
		(GetPlayerMetaFlags(stateWord) & flagMask) != 0;

	public static uint WithFlag(uint stateWord, byte flagMask, bool enabled)
	{
		if (flagMask == 0 || (flagMask & (flagMask - 1)) != 0)
			throw new ArgumentOutOfRangeException(nameof(flagMask), "Exactly one boolean mask is required.");

		byte playerMeta = GetPlayerMetaFlags(stateWord);
		playerMeta = enabled
			? (byte)(playerMeta | flagMask)
			: (byte)(playerMeta & ~flagMask);
		return (stateWord & ~PlayerMetaWordMask) | playerMeta;
	}
}
