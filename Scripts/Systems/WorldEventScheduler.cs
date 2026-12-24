using System;
using Sinerys.Core.Persistence;

namespace Convergence.Systems;

public readonly record struct WorldEventSnapshot(
	bool IsActive,
	string BossId,
	long NextUnixSeconds);

public sealed class WorldEventScheduler
{
	public const long IntervalSeconds = 4 * 60 * 60;

	public WorldEventSnapshot Evaluate(WorldEventSaveData state, long utcUnixSeconds)
	{
		ArgumentNullException.ThrowIfNull(state);
		if (utcUnixSeconds < 0)
			throw new ArgumentOutOfRangeException(nameof(utcUnixSeconds));

		long next = state.NextEventUnixSeconds > 0
			? state.NextEventUnixSeconds
			: utcUnixSeconds + IntervalSeconds;
		state.NextEventUnixSeconds = next;

		if (utcUnixSeconds >= next)
		{
			state.LastEventUnixSeconds = next;
			state.NextEventUnixSeconds = next + IntervalSeconds;
			state.WorldBossActive = true;
			state.ActiveWorldBossId = "world_boss:mirror_horde";
			next = state.NextEventUnixSeconds;
		}

		return new WorldEventSnapshot(
			state.WorldBossActive,
			state.ActiveWorldBossId,
			next);
	}

	public void CloseActiveWorldBoss(WorldEventSaveData state)
	{
		ArgumentNullException.ThrowIfNull(state);
		state.WorldBossActive = false;
		state.ActiveWorldBossId = string.Empty;
		state.WorldBossHealthPercent = 100;
	}
}
