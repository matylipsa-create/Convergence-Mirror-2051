using System;
using Sinerys.Core.Persistence;

namespace Convergence.Systems;

public readonly record struct WorldEventSnapshot(
	bool IsActive,
	string BossId,
	long NextUnixSeconds);

public static class BossCountdownSchedule
{
	public const long WarningSeconds = 5 * 60;
	public const long WarningToleranceSeconds = 5;

	public static long SecondsUntilNextCallback(long targetUnixSeconds, long utcUnixSeconds)
	{
		if (targetUnixSeconds <= 0)
			throw new ArgumentOutOfRangeException(nameof(targetUnixSeconds));
		if (utcUnixSeconds < 0)
			throw new ArgumentOutOfRangeException(nameof(utcUnixSeconds));

		long remaining = targetUnixSeconds - utcUnixSeconds;
		return remaining > WarningSeconds
			? remaining - WarningSeconds
			: Math.Max(0L, remaining);
	}

	public static bool IsWarningDue(long targetUnixSeconds, long utcUnixSeconds)
	{
		if (targetUnixSeconds <= 0)
			throw new ArgumentOutOfRangeException(nameof(targetUnixSeconds));
		if (utcUnixSeconds < 0)
			throw new ArgumentOutOfRangeException(nameof(utcUnixSeconds));

		long remaining = targetUnixSeconds - utcUnixSeconds;
		return remaining <= WarningSeconds &&
			remaining >= WarningSeconds - WarningToleranceSeconds;
	}
}

public sealed class WorldEventScheduler
{
	public const long IntervalSeconds = 4 * 60 * 60;
	public const int HostEventIntervalHours = 4;

	public static long GetNextHostLocalBoundaryUnixSeconds(long utcUnixSeconds) =>
		GetNextLocalBoundaryUnixSeconds(utcUnixSeconds, TimeZoneInfo.Local);

	public static long GetNextLocalBoundaryUnixSeconds(
		long utcUnixSeconds,
		TimeZoneInfo localTimeZone)
	{
		if (utcUnixSeconds < 0)
			throw new ArgumentOutOfRangeException(nameof(utcUnixSeconds));
		ArgumentNullException.ThrowIfNull(localTimeZone);

		DateTime localNow = TimeZoneInfo.ConvertTimeFromUtc(
			DateTimeOffset.FromUnixTimeSeconds(utcUnixSeconds).UtcDateTime,
			localTimeZone);
		int nextBoundaryHour =
			(localNow.Hour / HostEventIntervalHours + 1) * HostEventIntervalHours;
		DateTime candidate = DateTime.SpecifyKind(
			localNow.Date.AddHours(nextBoundaryHour),
			DateTimeKind.Unspecified);

		for (int attempt = 0; attempt < 12; attempt++, candidate = candidate.AddHours(HostEventIntervalHours))
		{
			if (localTimeZone.IsInvalidTime(candidate))
				continue;

			if (localTimeZone.IsAmbiguousTime(candidate))
			{
				long earliestFutureBoundary = long.MaxValue;
				foreach (TimeSpan offset in localTimeZone.GetAmbiguousTimeOffsets(candidate))
				{
					long boundary = new DateTimeOffset(candidate, offset).ToUnixTimeSeconds();
					if (boundary > utcUnixSeconds && boundary < earliestFutureBoundary)
						earliestFutureBoundary = boundary;
				}

				if (earliestFutureBoundary != long.MaxValue)
					return earliestFutureBoundary;
				continue;
			}

			long next = new DateTimeOffset(
				candidate,
				localTimeZone.GetUtcOffset(candidate)).ToUnixTimeSeconds();
			if (next > utcUnixSeconds)
				return next;
		}

		throw new InvalidOperationException(
			"Could not resolve a future four-hour host-local event boundary.");
	}

	public WorldEventSnapshot Evaluate(WorldEventSaveData state, long utcUnixSeconds)
	{
		ArgumentNullException.ThrowIfNull(state);
		if (utcUnixSeconds < 0)
			throw new ArgumentOutOfRangeException(nameof(utcUnixSeconds));

		long next = state.NextEventUnixSeconds > 0
			? state.NextEventUnixSeconds
			: GetNextHostLocalBoundaryUnixSeconds(utcUnixSeconds);
		state.NextEventUnixSeconds = next;

		if (utcUnixSeconds >= next)
		{
			state.LastEventUnixSeconds = next;
			state.NextEventUnixSeconds = GetNextHostLocalBoundaryUnixSeconds(utcUnixSeconds);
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
