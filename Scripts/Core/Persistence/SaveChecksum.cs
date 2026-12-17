using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Sinerys.Core.Persistence;

public static class SaveChecksum
{
	private static readonly JsonSerializerOptions Options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	public static string Compute(GameSaveData data)
	{
		ArgumentNullException.ThrowIfNull(data);
		if (string.Equals(data.SchemaVersion, "1.0", StringComparison.Ordinal) ||
			string.Equals(data.SchemaVersion, "1.0.0", StringComparison.Ordinal))
		{
			LegacyChecksumPayload legacyPayload = new()
			{
				SchemaVersion = data.SchemaVersion,
				LastSavedTimestamp = data.LastSavedTimestamp,
				PlayerName = data.PlayerName,
				CompletedMissions = data.CompletedMissions,
				UnlockedBiomes = data.UnlockedBiomes,
				MissionScores = data.MissionScores,
				TotalCurrency = data.TotalCurrency,
				PowerUpsInventory = data.PowerUpsInventory,
				MasterVolume = data.MasterVolume,
				MantisVisionEnabled = data.MantisVisionEnabled,
				ReduceMotion = data.ReduceMotion,
				HapticFeedback = data.HapticFeedback
			};
			return ComputePayloadHash(legacyPayload);
		}

		if (!string.Equals(data.SchemaVersion, SaveSchema.Current, StringComparison.Ordinal))
		{
			ChecksumPayload legacyPayload = new()
			{
				SchemaVersion = data.SchemaVersion,
				LastSavedTimestamp = data.LastSavedTimestamp,
				PlayerName = data.PlayerName,
				AegisColor = data.AegisColor,
				PilotStyle = data.PilotStyle,
				CompletedMissions = data.CompletedMissions,
				UnlockedBiomes = data.UnlockedBiomes,
				MissionScores = data.MissionScores,
				TotalCurrency = data.TotalCurrency,
				PowerUpsInventory = data.PowerUpsInventory,
				MasterVolume = data.MasterVolume,
				MantisVisionEnabled = data.MantisVisionEnabled,
				ReduceMotion = data.ReduceMotion,
				HapticFeedback = data.HapticFeedback
			};
			return ComputePayloadHash(legacyPayload);
		}

		CurrentChecksumPayload payload = new()
		{
			SchemaVersion = data.SchemaVersion,
			LastSavedTimestamp = data.LastSavedTimestamp,
			PlayerName = data.PlayerName,
			AegisColor = data.AegisColor,
			PilotStyle = data.PilotStyle,
			CompletedMissions = data.CompletedMissions,
			UnlockedBiomes = data.UnlockedBiomes,
			MissionScores = data.MissionScores,
			TotalCurrency = data.TotalCurrency,
			PowerUpsInventory = data.PowerUpsInventory,
			Alluvion = data.Alluvion,
			MasterVolume = data.MasterVolume,
			MantisVisionEnabled = data.MantisVisionEnabled,
			ReduceMotion = data.ReduceMotion,
			HapticFeedback = data.HapticFeedback
		};

		return ComputePayloadHash(payload);
	}

	private static string ComputePayloadHash<T>(T payload)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, Options));
		return Convert.ToHexString(SHA256.HashData(bytes));
	}

	public static bool Verify(GameSaveData data)
	{
		if (data is null || string.IsNullOrWhiteSpace(data.Checksum))
		{
			return false;
		}

		try
		{
			byte[] expected = Convert.FromHexString(data.Checksum);
			byte[] actual = Convert.FromHexString(Compute(data));
			return expected.Length == actual.Length &&
				CryptographicOperations.FixedTimeEquals(expected, actual);
		}
		catch (FormatException)
		{
			return false;
		}
	}

	private sealed class ChecksumPayload
	{
		public string SchemaVersion { get; init; } = string.Empty;
		public long LastSavedTimestamp { get; init; }
		public string PlayerName { get; init; } = string.Empty;
		public string AegisColor { get; init; } = string.Empty;
		public string PilotStyle { get; init; } = string.Empty;
		public int CompletedMissions { get; init; }
		public System.Collections.Generic.List<string> UnlockedBiomes { get; init; } = new();
		public System.Collections.Generic.Dictionary<string, int> MissionScores { get; init; } = new();
		public int TotalCurrency { get; init; }
		public System.Collections.Generic.Dictionary<string, int> PowerUpsInventory { get; init; } = new();
		public float MasterVolume { get; init; }
		public bool MantisVisionEnabled { get; init; }
		public bool ReduceMotion { get; init; }
		public bool HapticFeedback { get; init; }
	}

	private sealed class CurrentChecksumPayload
	{
		public string SchemaVersion { get; init; } = string.Empty;
		public long LastSavedTimestamp { get; init; }
		public string PlayerName { get; init; } = string.Empty;
		public string AegisColor { get; init; } = string.Empty;
		public string PilotStyle { get; init; } = string.Empty;
		public int CompletedMissions { get; init; }
		public System.Collections.Generic.List<string> UnlockedBiomes { get; init; } = new();
		public System.Collections.Generic.Dictionary<string, int> MissionScores { get; init; } = new();
		public int TotalCurrency { get; init; }
		public System.Collections.Generic.Dictionary<string, int> PowerUpsInventory { get; init; } = new();
		public AlluvionSaveData? Alluvion { get; init; }
		public float MasterVolume { get; init; }
		public bool MantisVisionEnabled { get; init; }
		public bool ReduceMotion { get; init; }
		public bool HapticFeedback { get; init; }
	}

	private sealed class LegacyChecksumPayload
	{
		public string SchemaVersion { get; init; } = string.Empty;
		public long LastSavedTimestamp { get; init; }
		public string PlayerName { get; init; } = string.Empty;
		public int CompletedMissions { get; init; }
		public System.Collections.Generic.List<string> UnlockedBiomes { get; init; } = new();
		public System.Collections.Generic.Dictionary<string, int> MissionScores { get; init; } = new();
		public int TotalCurrency { get; init; }
		public System.Collections.Generic.Dictionary<string, int> PowerUpsInventory { get; init; } = new();
		public float MasterVolume { get; init; }
		public bool MantisVisionEnabled { get; init; }
		public bool ReduceMotion { get; init; }
		public bool HapticFeedback { get; init; }
	}
}
