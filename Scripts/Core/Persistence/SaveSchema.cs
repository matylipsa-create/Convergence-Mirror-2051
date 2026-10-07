using System;
using System.Collections.Generic;

namespace Sinerys.Core.Persistence;

public static class SaveSchema
{
	public const string Current = "1.0.0";

	private static readonly Dictionary<string, Func<GameSaveData, GameSaveData>> Migrations =
		new(StringComparer.Ordinal)
		{
			["1.0"] = MigrateLegacyOneZero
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
		data.SchemaVersion = Current;
		return data;
	}
}
