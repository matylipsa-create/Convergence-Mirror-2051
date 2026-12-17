using Godot;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Convergence.Progression;
using Sinerys.Vision.Core.Resilience;
using IOFile = System.IO.File;
using IOFileMode = System.IO.FileMode;
using IOFileShare = System.IO.FileShare;
using IOFileStream = System.IO.FileStream;
using IOPath = System.IO.Path;
using IODirectory = System.IO.Directory;

namespace Sinerys.Core.Persistence;

[GlobalClass]
public partial class SaveManager : Node
{
	[Signal]
	public delegate void GameSavedEventHandler(int slot);

	[Signal]
	public delegate void GameLoadedEventHandler(int slot);

	[Signal]
	public delegate void SaveFailedEventHandler(int slot, string reason);

	[Signal]
	public delegate void LoadFailedEventHandler(int slot, string reason);

	private const string SavePathPrefix = "user://savegame_slot_";
	private const string CorruptBackupPathPrefix = "user://corrupt_backup_";

	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true
	};

	private readonly object _slotLocksGate = new();
	private readonly Dictionary<int, SemaphoreSlim> _slotLocks = new();
	private readonly CircuitBreaker _storageCircuitBreaker = new("save-storage");

	public GameSaveData CurrentData { get; private set; } = new();
	public bool WasLastLoadRecoveredFromBackup { get; private set; }

	public override async void _Ready()
	{
		GD.Print("[SaveManager] Inicializado.");
		if (!FileAccess.FileExists(GetSavePath(1)))
		{
			GD.Print("[SaveManager] No existing save in slot 1; starting with new data.");
			return;
		}

		if (await LoadGameAsync(1))
			GD.Print($"[SaveManager] Loaded slot 1 with {CurrentData.TotalCurrency} points.");
	}

	public async Task<bool> SaveGameAsync(int slot = 1)
	{
		if (!IsValidSlot(slot))
		{
			return FailSave(slot, "invalid_slot");
		}

		SemaphoreSlim slotLock = GetSlotLock(slot);
		await slotLock.WaitAsync();
		try
		{
			if (!IsValidData(CurrentData, out string validationError))
			{
				return FailSave(slot, validationError);
			}

			GameSaveData source = CurrentData;
			GameSaveData snapshot = CloneData(source);

			snapshot.SchemaVersion = SaveSchema.Current;
			snapshot.LastSavedTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			source.SchemaVersion = snapshot.SchemaVersion;
			source.LastSavedTimestamp = snapshot.LastSavedTimestamp;
			if (!_storageCircuitBreaker.CanExecute())
			{
				return FailSave(slot, $"circuit_open:{_storageCircuitBreaker.Name}");
			}

			string savePath = ProjectSettings.GlobalizePath(GetSavePath(slot));
			(bool written, string writeError, string checksum) = await Task.Run(() =>
			{
				snapshot.Checksum = SaveChecksum.Compute(snapshot);
				string json = JsonSerializer.Serialize(snapshot, JsonOptions);
				bool success = TryWriteAtomicallyCore(savePath, json, out string reason);
				return (success, reason, snapshot.Checksum);
			});
			source.Checksum = checksum;
			if (!written)
			{
				_storageCircuitBreaker.RecordFailure();
				return FailSave(slot, writeError);
			}

			_storageCircuitBreaker.RecordSuccess();
			EmitSignal(SignalName.GameSaved, slot);
			return true;
		}
		catch (Exception exception)
		{
			_storageCircuitBreaker.RecordFailure();
			return FailSave(slot, exception.Message);
		}
		finally
		{
			slotLock.Release();
		}
	}

	public async Task<bool> LoadGameAsync(int slot = 1)
	{
		WasLastLoadRecoveredFromBackup = false;
		if (!IsValidSlot(slot))
		{
			CurrentData = new GameSaveData();
			return FailLoad(slot, "invalid_slot");
		}

		SemaphoreSlim slotLock = GetSlotLock(slot);
		await slotLock.WaitAsync();
		try
		{
			string savePath = GetSavePath(slot);
			if (!FileAccess.FileExists(savePath))
			{
				if (TryRecoverBackup(slot, out string recoveryError))
					return true;

				CurrentData = new GameSaveData();
				return FailLoad(slot, $"slot_empty;backup_recovery_failed:{recoveryError}");
			}

			if (!TryReadText(savePath, out string json, out string readError))
			{
				if (TryRecoverBackup(slot, out string recoveryError))
					return true;

				return FailLoad(slot, $"{readError};backup_recovery_failed:{recoveryError}");
			}

			GameSaveData? loaded;
			try
			{
				loaded = JsonSerializer.Deserialize<GameSaveData>(json, JsonOptions);
			}
			catch (JsonException exception)
			{
				if (TryRecoverBackup(slot, out string recoveryErrorMalformed))
					return true;

				return FailCorruptLoad(
					slot,
					$"json_malformed:{exception.Message};backup_recovery_failed:{recoveryErrorMalformed}");
			}

			if (loaded is null)
			{
				if (TryRecoverBackup(slot, out string recoveryErrorNull))
					return true;

				return FailCorruptLoad(
					slot,
					$"null_data;backup_recovery_failed:{recoveryErrorNull}");
			}

			if (!IsValidData(loaded, out string validationError) || !SaveChecksum.Verify(loaded))
			{
				if (TryRecoverBackup(slot, out string recoveryErrorValidation))
					return true;

				return FailCorruptLoad(slot, string.IsNullOrEmpty(validationError)
					? $"checksum_mismatch;backup_recovery_failed:{recoveryErrorValidation}"
					: $"{validationError};backup_recovery_failed:{recoveryErrorValidation}");
			}

			if (!SaveSchema.IsCompatible(loaded.SchemaVersion))
			{
				if (!SaveSchema.TryMigrate(loaded, out loaded))
				{
					if (TryRecoverBackup(slot, out string recoveryErrorMigration))
						return true;

					return FailCorruptLoad(
						slot,
						$"no_migration;backup_recovery_failed:{recoveryErrorMigration}");
				}

				loaded.SchemaVersion = SaveSchema.Current;
				loaded.Checksum = SaveChecksum.Compute(loaded);
				if (!TryWriteAtomically(savePath, JsonSerializer.Serialize(loaded, JsonOptions),
					out string migrationWriteError))
				{
					CurrentData = loaded;
					EmitSignal(SignalName.LoadFailed, slot, $"migration_persist_failed:{migrationWriteError}");
					return false;
				}
			}

			CurrentData = loaded;
			EmitSignal(SignalName.GameLoaded, slot);
			return true;
		}
		catch (Exception exception)
		{
			CurrentData = new GameSaveData();
			return FailLoad(slot, exception.Message);
		}
		finally
		{
			slotLock.Release();
		}
	}

	public void ResetInMemory()
	{
		CurrentData = new GameSaveData();
	}

	public bool DeleteSlot(int slot)
	{
		if (!IsValidSlot(slot))
		{
			return false;
		}

		SemaphoreSlim slotLock = GetSlotLock(slot);
		slotLock.Wait();
		try
		{
			string savePath = GetSavePath(slot);
			if (!FileAccess.FileExists(savePath))
			{
				return false;
			}

			if (!TryRemoveFile(savePath))
			{
				return false;
			}

			TryRemoveFile($"{savePath}.bak");
			TryRemoveFile($"{savePath}.tmp");
			TryRemoveFile($"{savePath}.swap");
			return true;
		}
		finally
		{
			slotLock.Release();
		}
	}

	public bool SlotExists(int slot)
	{
		return IsValidSlot(slot) && FileAccess.FileExists(GetSavePath(slot));
	}

	private SemaphoreSlim GetSlotLock(int slot)
	{
		lock (_slotLocksGate)
		{
			if (!_slotLocks.TryGetValue(slot, out SemaphoreSlim? slotLock) || slotLock is null)
			{
				slotLock = new SemaphoreSlim(1, 1);
				_slotLocks.Add(slot, slotLock);
			}

			return slotLock;
		}
	}

	private static string GetSavePath(int slot)
	{
		return $"{SavePathPrefix}{slot}.json";
	}

	private static bool IsValidSlot(int slot)
	{
		return slot > 0;
	}

	private static GameSaveData CloneData(GameSaveData source)
	{
		return new GameSaveData
		{
			SchemaVersion = source.SchemaVersion,
			LastSavedTimestamp = source.LastSavedTimestamp,
			Checksum = source.Checksum,
			PlayerName = source.PlayerName,
			AegisColor = source.AegisColor,
			PilotStyle = source.PilotStyle,
			CompletedMissions = source.CompletedMissions,
			UnlockedBiomes = new List<string>(source.UnlockedBiomes),
			MissionScores = new Dictionary<string, int>(source.MissionScores),
			TotalCurrency = source.TotalCurrency,
			PowerUpsInventory = new Dictionary<string, int>(source.PowerUpsInventory),
			PlayerProfile = source.PlayerProfile.Clone(),
			ModeMilestones = CloneModeMilestones(source.ModeMilestones),
			ModeProgress = null,
			WorldEvent = source.WorldEvent.Clone(),
			AegisLoadout = source.AegisLoadout.Clone(),
			Alluvion = source.Alluvion.Clone(),
			MasterVolume = source.MasterVolume,
			MantisVisionEnabled = source.MantisVisionEnabled,
			ReduceMotion = source.ReduceMotion,
			HapticFeedback = source.HapticFeedback
		};
	}

	private static Dictionary<string, ModeMilestoneSaveData> CloneModeMilestones(
		Dictionary<string, ModeMilestoneSaveData>? source)
	{
		Dictionary<string, ModeMilestoneSaveData> clone = new(StringComparer.Ordinal);
		if (source is null)
			return clone;
		foreach ((string key, ModeMilestoneSaveData value) in source)
		{
			if (value is null)
				continue;
			clone[key] = new ModeMilestoneSaveData
			{
				HighestWave = value.HighestWave,
				CompletedCampaignMissions = value.CompletedCampaignMissions,
				WorldEventsCompleted = value.WorldEventsCompleted,
				BestArenaScore = value.BestArenaScore
			};
		}
		return clone;
	}

	private static bool IsValidData(GameSaveData data, out string reason)
	{
		if (string.IsNullOrWhiteSpace(data.SchemaVersion) ||
			string.IsNullOrWhiteSpace(data.PlayerName) ||
			string.IsNullOrWhiteSpace(data.AegisColor) ||
			string.IsNullOrWhiteSpace(data.PilotStyle) ||
			data.UnlockedBiomes is null ||
			data.MissionScores is null ||
			data.PowerUpsInventory is null ||
			data.PlayerProfile is null ||
			data.ModeMilestones is null ||
			data.WorldEvent is null ||
			data.AegisLoadout is null ||
			data.Alluvion is null ||
			!float.IsFinite(data.MasterVolume) || data.MasterVolume < 0.0f || data.MasterVolume > 1.0f ||
			data.CompletedMissions < 0 || data.TotalCurrency < 0)
		{
			reason = "invalid_save_data";
			return false;
		}

		reason = string.Empty;
		return true;
	}

	public static bool TryValidateData(GameSaveData data, out string reason)
	{
		ArgumentNullException.ThrowIfNull(data);
		return IsValidData(data, out reason);
	}

	private bool TryWriteAtomically(string savePath, string json, out string reason)
	{
		if (!_storageCircuitBreaker.CanExecute())
		{
			reason = $"circuit_open:{_storageCircuitBreaker.Name}";
			return false;
		}

		try
		{
			bool written = TryWriteAtomicallyCore(ProjectSettings.GlobalizePath(savePath), json, out reason);
			if (written)
				_storageCircuitBreaker.RecordSuccess();
			else
				_storageCircuitBreaker.RecordFailure();

			return written;
		}
		catch (Exception exception)
		{
			_storageCircuitBreaker.RecordFailure();
			reason = $"io_exception:{exception.Message}";
			return false;
		}
	}

	private bool TryReadText(string path, out string text, out string reason)
	{
		text = string.Empty;
		if (!_storageCircuitBreaker.CanExecute())
		{
			reason = $"circuit_open:{_storageCircuitBreaker.Name}";
			return false;
		}

		try
		{
			using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
			if (file is null)
			{
				_storageCircuitBreaker.RecordFailure();
				reason = $"open_failed:{path}:{FileAccess.GetOpenError()}";
				return false;
			}

			text = file.GetAsText();
			_storageCircuitBreaker.RecordSuccess();
			reason = string.Empty;
			return true;
		}
		catch (Exception exception)
		{
			_storageCircuitBreaker.RecordFailure();
			reason = $"read_exception:{exception.Message}";
			return false;
		}
	}

	private static bool TryWriteAtomicallyCore(string savePath, string json, out string reason)
	{
		string temporaryPath = $"{savePath}.tmp";
		string backupPath = $"{savePath}.bak";
		string backupTemporaryPath = $"{backupPath}.tmp";
		string displacedPath = $"{savePath}.swap";

		try
		{
			string? directory = IOPath.GetDirectoryName(savePath);
			if (string.IsNullOrEmpty(directory))
			{
				reason = "save_directory_missing";
				return false;
			}

			IODirectory.CreateDirectory(directory);
			WriteTextToDisk(temporaryPath, json);

			bool hadPreviousSave = IOFile.Exists(savePath);
			if (hadPreviousSave)
			{
				IOFile.Copy(savePath, backupTemporaryPath, overwrite: true);
				DeleteFileIfPresent(backupPath);
				IOFile.Move(backupTemporaryPath, backupPath);

				DeleteFileIfPresent(displacedPath);
				IOFile.Move(savePath, displacedPath);
			}

			try
			{
				IOFile.Move(temporaryPath, savePath);
				if (hadPreviousSave)
				{
					DeleteFileIfPresent(displacedPath);
				}

				reason = string.Empty;
				return true;
			}
			catch (Exception moveException)
			{
				DeleteFileIfPresent(temporaryPath);
				string rollbackError = string.Empty;
				if (hadPreviousSave)
				{
					try
					{
						IOFile.Move(displacedPath, savePath);
					}
					catch (Exception exception)
					{
						rollbackError = $"; rollback_failed:{exception.Message}";
					}
				}

				reason = $"rename_failed:{savePath}:{moveException.Message}{rollbackError}";
				return false;
			}
		}
		catch (Exception exception)
		{
			DeleteFileIfPresent(temporaryPath);
			DeleteFileIfPresent(backupTemporaryPath);
			reason = $"io_exception:{exception.Message}";
			return false;
		}
	}

	private static void WriteTextToDisk(string path, string text)
	{
		byte[] contents = Encoding.UTF8.GetBytes(text);
		using IOFileStream stream = new(path, IOFileMode.Create, System.IO.FileAccess.Write, IOFileShare.None);
		stream.Write(contents);
		stream.Flush(flushToDisk: true);
	}

	private static void DeleteFileIfPresent(string path)
	{
		if (IOFile.Exists(path))
		{
			IOFile.Delete(path);
		}
	}

	private bool TryWriteText(string path, string text, out string reason)
	{
		using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
		if (file is null)
		{
			reason = $"open_failed:{path}:{FileAccess.GetOpenError()}";
			return false;
		}

		file.StoreString(text);
		file.Flush();
		Error error = file.GetError();
		if (error != Error.Ok)
		{
			reason = $"write_failed:{path}:{error}";
			return false;
		}

		reason = string.Empty;
		return true;
	}

	private bool TryCopyTextFile(string sourcePath, string destinationPath, out string reason)
	{
		using FileAccess? source = FileAccess.Open(sourcePath, FileAccess.ModeFlags.Read);
		if (source is null)
		{
			reason = $"backup_source_open_failed:{FileAccess.GetOpenError()}";
			return false;
		}

		return TryWriteText(destinationPath, source.GetAsText(), out reason);
	}

	private bool TryRename(string sourcePath, string destinationPath, out string reason)
	{
		Error error = DirAccess.RenameAbsolute(
			ProjectSettings.GlobalizePath(sourcePath),
			ProjectSettings.GlobalizePath(destinationPath));
		if (error != Error.Ok)
		{
			reason = $"rename_failed:{sourcePath}:{destinationPath}:{error}";
			return false;
		}

		reason = string.Empty;
		return true;
	}

	private static bool TryRemoveFile(string path)
	{
		if (!FileAccess.FileExists(path))
		{
			return true;
		}

		return DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(path)) == Error.Ok;
	}

	private bool FailSave(int slot, string reason)
	{
		GD.PushError($"[SaveManager] Save failed for slot {slot}: {reason}");
		EmitSignal(SignalName.SaveFailed, slot, reason);
		return false;
	}

	private bool FailLoad(int slot, string reason)
	{
		GD.PushError($"[SaveManager] Load failed for slot {slot}: {reason}");
		EmitSignal(SignalName.LoadFailed, slot, reason);
		return false;
	}

	private bool FailCorruptLoad(int slot, string reason)
	{
		if (!TryBackupCorruptFile(slot, out string backupError))
		{
			reason = $"{reason}; backup_failed:{backupError}";
		}

		CurrentData = new GameSaveData();
		return FailLoad(slot, reason);
	}

	private bool TryBackupCorruptFile(int slot, out string reason)
	{
		string savePath = GetSavePath(slot);
		if (!FileAccess.FileExists(savePath))
		{
			reason = string.Empty;
			return true;
		}

		for (int attempt = 0; attempt < 100; attempt++)
		{
			string backupPath =
				$"{CorruptBackupPathPrefix}{slot}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{attempt}.json";
			if (FileAccess.FileExists(backupPath))
			{
				continue;
			}

			return TryRename(savePath, backupPath, out reason);
		}

		reason = "backup_name_exhausted";
		return false;
	}

	private bool TryRecoverBackup(int slot, out string reason)
	{
		string savePath = GetSavePath(slot);
		string backupPath = $"{savePath}.bak";
		if (!FileAccess.FileExists(backupPath))
		{
			reason = "backup_not_found";
			return false;
		}
		if (!TryReadText(backupPath, out string backupJson, out reason))
			return false;

		GameSaveData? recovered;
		try
		{
			recovered = JsonSerializer.Deserialize<GameSaveData>(backupJson, JsonOptions);
		}
		catch (JsonException)
		{
			reason = "backup_json_malformed";
			return false;
		}

		if (recovered is null)
		{
			reason = "backup_null_data";
			return false;
		}
		if (!IsValidData(recovered, out reason))
			return false;
		if (!SaveChecksum.Verify(recovered))
		{
			reason = "backup_checksum_mismatch";
			return false;
		}
		if (!SaveSchema.IsCompatible(recovered.SchemaVersion))
		{
			if (!SaveSchema.TryMigrate(recovered, out recovered))
			{
				reason = "backup_no_migration";
				return false;
			}

			recovered.SchemaVersion = SaveSchema.Current;
			recovered.Checksum = SaveChecksum.Compute(recovered);
		}

		if (FileAccess.FileExists(savePath) && !TryBackupCorruptFile(slot, out string archiveError))
		{
			reason = $"corrupt_primary_archive_failed:{archiveError}";
			return false;
		}
		if (!TryWriteAtomically(savePath, JsonSerializer.Serialize(recovered, JsonOptions), out reason))
			return false;

		CurrentData = recovered;
		WasLastLoadRecoveredFromBackup = true;
		EmitSignal(SignalName.GameLoaded, slot);
		return true;
	}
}
