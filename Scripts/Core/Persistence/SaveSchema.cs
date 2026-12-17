using System;
using System.Collections.Generic;
using Convergence.Progression;

namespace Sinerys.Core.Persistence;

public static class SaveSchema
{
	public const string Current = "1.4.0";

	private static readonly Dictionary<string, Func<GameSaveData, GameSaveData>> Migrations =
		new(StringComparer.Ordinal)
		{
			["1.0"] = MigrateLegacyOneZero,
			["1.0.0"] = MigrateOneZeroZero,
			["1.1.0"] = MigrateOneOneZero,
			["1.2.0"] = MigrateOneTwoZero,
			["1.3.0"] = MigrateOneThreeZero
		};

	public static bool IsCompatible(string? version)
	{
		return string.Equals(version, Current, StringComparison.Ordinal);
	}

	public static bool TryMigrate(GameSaveData data, out GameSaveData migrated)
	{
		ArgumentNullException.ThrowIfNull(data);
		migrated = data;
		HashSet<string> visitedVersions = new(StringComparer.Ordinal);

		while (!IsCompatible(migrated.SchemaVersion))
		{
			string sourceVersion = migrated.SchemaVersion;
			if (string.IsNullOrWhiteSpace(sourceVersion) ||
				!visitedVersions.Add(sourceVersion) ||
				!Migrations.TryGetValue(sourceVersion, out Func<GameSaveData, GameSaveData>? migration))
			{
				return false;
			}

			GameSaveData next = migration(migrated);
			if (next is null ||
				string.Equals(next.SchemaVersion, sourceVersion, StringComparison.Ordinal))
			{
				return false;
			}

			migrated = next;
		}

		return true;
	}

	private static GameSaveData MigrateLegacyOneZero(GameSaveData data)
	{
		data.SchemaVersion = "1.0.0";
		return data;
	}

	private static GameSaveData MigrateOneZeroZero(GameSaveData data)
	{
		data.AegisColor = string.IsNullOrWhiteSpace(data.AegisColor)
			? "steel_blue"
			: data.AegisColor;
		data.PilotStyle = string.IsNullOrWhiteSpace(data.PilotStyle)
			? "vanguard"
			: data.PilotStyle;
		data.SchemaVersion = "1.1.0";
		return data;
	}

	private static GameSaveData MigrateOneOneZero(GameSaveData data)
	{
		data.PlayerProfile ??= new PlayerProfileSaveData();
		data.ModeMilestones ??= new Dictionary<string, ModeMilestoneSaveData>();
		data.WorldEvent ??= new WorldEventSaveData();
		data.AegisLoadout ??= new AegisLoadoutSaveData();
		data.SchemaVersion = "1.2.0";
		return data;
	}

	private static GameSaveData MigrateOneTwoZero(GameSaveData data)
	{
		data.PlayerProfile ??= new PlayerProfileSaveData();
		if (data.ModeProgress is not null)
		{
			int experience = 0;
			int skillPoints = 0;
			foreach ((string _, LegacyModeProgressSaveData progress) in data.ModeProgress)
			{
				experience = checked(experience + Math.Max(0, progress.Experience));
				skillPoints = checked(skillPoints + Math.Max(0, progress.SkillPoints));
				foreach ((string skillId, int rank) in progress.Skills ?? new())
				{
					data.PlayerProfile.Skills.TryGetValue(skillId, out int previous);
					data.PlayerProfile.Skills[skillId] = checked(previous + Math.Max(0, rank));
				}
			}
			data.PlayerProfile.Experience = checked(data.PlayerProfile.Experience + experience);
			data.PlayerProfile.SkillPoints = checked(data.PlayerProfile.SkillPoints + skillPoints);
			data.ModeProgress = null;
		}
		data.ModeMilestones ??= new Dictionary<string, ModeMilestoneSaveData>();
		data.WorldEvent ??= new WorldEventSaveData();
		data.AegisLoadout ??= new AegisLoadoutSaveData();
		data.SchemaVersion = "1.3.0";
		return data;
	}

	private static GameSaveData MigrateOneThreeZero(GameSaveData data)
	{
		data.Alluvion ??= new AlluvionSaveData();
		data.SchemaVersion = Current;
		return data;
	}
}
