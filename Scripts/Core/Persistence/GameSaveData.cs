using System;
using System.Collections.Generic;
using Convergence.Progression;

namespace Sinerys.Core.Persistence;

[Serializable]
public sealed class GameSaveData
{
	public string SchemaVersion { get; set; } = SaveSchema.Current;
	public long LastSavedTimestamp { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
	public string Checksum { get; set; } = string.Empty;

	public string PlayerName { get; set; } = "Operador";
	public string AegisColor { get; set; } = "steel_blue";
	public string PilotStyle { get; set; } = "vanguard";
	public int CompletedMissions { get; set; }

	public List<string> UnlockedBiomes { get; set; } = new() { "JurassicJungle" };
	public Dictionary<string, int> MissionScores { get; set; } = new();

	public int TotalCurrency { get; set; }
	public Dictionary<string, int> PowerUpsInventory { get; set; } = new();
	public PlayerProfileSaveData PlayerProfile { get; set; } = new();
	public Dictionary<string, ModeMilestoneSaveData> ModeMilestones { get; set; } = new();
	public Dictionary<string, LegacyModeProgressSaveData>? ModeProgress { get; set; }
	public WorldEventSaveData WorldEvent { get; set; } = new();
	public AegisLoadoutSaveData AegisLoadout { get; set; } = new();
	public AlluvionSaveData Alluvion { get; set; } = new();

	public float MasterVolume { get; set; } = 1.0f;
	public bool MantisVisionEnabled { get; set; }
	public bool ReduceMotion { get; set; }
	public bool HapticFeedback { get; set; } = true;
}

[Serializable]
public sealed class WorldEventSaveData
{
	public long LastEventUnixSeconds { get; set; }
	public long NextEventUnixSeconds { get; set; }
	public string ActiveWorldBossId { get; set; } = string.Empty;
	public bool WorldBossActive { get; set; }
	public int WorldBossHealthPercent { get; set; } = 100;
	public WorldEventSaveData Clone() => new()
	{
		LastEventUnixSeconds = LastEventUnixSeconds,
		NextEventUnixSeconds = NextEventUnixSeconds,
		ActiveWorldBossId = ActiveWorldBossId,
		WorldBossActive = WorldBossActive,
		WorldBossHealthPercent = WorldBossHealthPercent
	};
}

[Serializable]
public sealed class AegisLoadoutSaveData
{
	public string ControlMode { get; set; } = "Sidekick";
	public AegisLoadoutSaveData Clone() => new()
	{
		ControlMode = ControlMode
	};
}

[Serializable]
public sealed class LootItemSaveData
{
	public string ItemId { get; set; } = string.Empty;
	public string PartId { get; set; } = string.Empty;
	public int Quantity { get; set; }
	public int Rank { get; set; } = 1;
}

[Serializable]
public sealed class PlayerProfileSaveData
{
	public int Level { get; set; } = 1;
	public int Experience { get; set; }
	public int SkillPoints { get; set; }
	public Dictionary<string, int> Skills { get; set; } = new(StringComparer.Ordinal);
	public Dictionary<string, int> Weapons { get; set; } = new(StringComparer.Ordinal);
	public Dictionary<string, int> Parts { get; set; } = new(StringComparer.Ordinal);
	public Dictionary<string, int> SetPieces { get; set; } = new(StringComparer.Ordinal);
	public Dictionary<string, int> Loot { get; set; } = new(StringComparer.Ordinal);
	public List<string> EquippedWeapons { get; set; } = new();
	public List<string> EquippedGambits { get; set; } = new();

	public PlayerProfileSaveData Clone()
	{
		return new PlayerProfileSaveData
		{
			Level = Level,
			Experience = Experience,
			SkillPoints = SkillPoints,
			Skills = new Dictionary<string, int>(Skills ?? new(), StringComparer.Ordinal),
			Weapons = new Dictionary<string, int>(Weapons ?? new(), StringComparer.Ordinal),
			Parts = new Dictionary<string, int>(Parts ?? new(), StringComparer.Ordinal),
			SetPieces = new Dictionary<string, int>(SetPieces ?? new(), StringComparer.Ordinal),
			Loot = new Dictionary<string, int>(Loot ?? new(), StringComparer.Ordinal),
			EquippedWeapons = new List<string>(EquippedWeapons ?? new()),
			EquippedGambits = new List<string>(EquippedGambits ?? new())
		};
	}
}

[Serializable]
public sealed class ModeMilestoneSaveData
{
	public int HighestWave { get; set; }
	public int CompletedCampaignMissions { get; set; }
	public int WorldEventsCompleted { get; set; }
	public int BestArenaScore { get; set; }
}

[Serializable]
public sealed class LegacyModeProgressSaveData
{
	public int Level { get; set; } = 1;
	public int Experience { get; set; }
	public int SkillPoints { get; set; }
	public Dictionary<string, int> Skills { get; set; } = new(StringComparer.Ordinal);
}
