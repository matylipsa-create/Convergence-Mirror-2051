using System;
using System.Collections.Generic;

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

	public float MasterVolume { get; set; } = 1.0f;
	public bool MantisVisionEnabled { get; set; }
	public bool ReduceMotion { get; set; }
	public bool HapticFeedback { get; set; } = true;
}
