using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Sinerys.Vision.Core.Resilience;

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

	public override void _Ready()
	{
		GD.Print("[SaveManager] Inicializado.");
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

			CurrentData.SchemaVersion = SaveSchema.Current;
			CurrentData.LastSavedTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			CurrentData.Checksum = SaveChecksum.Compute(CurrentData);

			string json = SaveAuthenticator.AppendHmac(JsonSerializer.Serialize(CurrentData, JsonOptions));
			if (!TryWriteAtomically(GetSavePath(slot), json, out string writeError))
			{
				return FailSave(slot, writeError);
			}

			EmitSignal(SignalName.GameSaved, slot);
			return true;
		}
		catch (Exception exception)
		{
			return FailSave(slot, exception.Message);
		}
		finally
		{
			slotLock.Release();
		}
	}

	public async Task<bool> LoadGameAsync(int slot = 1)
	{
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
			string[] candidates = { savePath, $"{savePath}.bak", $"{savePath}.swap" };
			List<string> failures = new();
			bool foundCandidate = false;

			foreach (string candidatePath in candidates)
			{
				if (!FileAccess.FileExists(candidatePath))
					continue;
				foundCandidate = true;

				if (!TryLoadCandidate(candidatePath, out GameSaveData? loaded, out bool migrated, out string error))
				{
					failures.Add($"{candidatePath}:{error}");
					continue;
				}

				if (candidatePath != savePath &&
					!TryRestoreCandidate(slot, candidatePath, savePath, out string restoreError))
				{
					CurrentData = new GameSaveData();
					return FailLoad(slot, $"recovery_restore_failed:{restoreError}");
				}

				if (migrated &&
					!TryWriteAtomically(savePath,
						SaveAuthenticator.AppendHmac(JsonSerializer.Serialize(loaded, JsonOptions)),
						out string migrationWriteError))
				{
					CurrentData = loaded!;
					EmitSignal(SignalName.LoadFailed, slot, $"migration_persist_failed:{migrationWriteError}");
					return false;
				}

				CurrentData = loaded!;
				if (candidatePath != savePath)
					GD.PushWarning($"[SaveManager] Recovered slot {slot} from '{candidatePath}'.");
				EmitSignal(SignalName.GameLoaded, slot);
				return true;
			}

			CurrentData = new GameSaveData();
			if (!foundCandidate)
				return FailLoad(slot, "slot_empty");

			string failureDetails = string.Join(" | ", failures);
			if (FileAccess.FileExists(savePath))
				return FailCorruptLoad(slot, failureDetails);
			return FailLoad(slot, failureDetails);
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
			string[] saveFiles =
			{
				savePath,
				$"{savePath}.bak",
				$"{savePath}.bak.tmp",
				$"{savePath}.tmp",
				$"{savePath}.swap",
				$"{savePath}.recovery.tmp"
			};
			bool foundSave = false;
			foreach (string path in saveFiles)
				foundSave |= FileAccess.FileExists(path);
			if (!foundSave)
				return false;

			foreach (string path in saveFiles)
			{
				if (!TryRemoveFile(path))
				{
					GD.PushError($"[SaveManager] Could not remove save file '{path}' for slot {slot}.");
					return false;
				}
			}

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

	private static bool IsValidData(GameSaveData data, out string reason)
	{
		if (string.IsNullOrWhiteSpace(data.SchemaVersion) ||
			string.IsNullOrWhiteSpace(data.PlayerName) ||
			data.UnlockedBiomes is null ||
			data.MissionScores is null ||
			data.PowerUpsInventory is null ||
			!float.IsFinite(data.MasterVolume) || data.MasterVolume < 0.0f || data.MasterVolume > 1.0f ||
			data.CompletedMissions < 0 || data.TotalCurrency < 0)
		{
			reason = "invalid_save_data";
			return false;
		}

		reason = string.Empty;
		return true;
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
			bool written = TryWriteAtomicallyCore(savePath, json, out reason);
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

	private bool TryLoadCandidate(
		string path,
		out GameSaveData? loaded,
		out bool migrated,
		out string reason)
	{
		loaded = null;
		migrated = false;
		if (!TryReadText(path, out string storedContent, out reason))
			return false;

		if (!SaveAuthenticator.TryExtractPayload(
				storedContent,
				out string json,
				out bool isAuthenticated,
				out reason))
		{
			reason = $"hmac_invalid:{reason}";
			return false;
		}

		migrated = !isAuthenticated;
		try
		{
			loaded = JsonSerializer.Deserialize<GameSaveData>(json, JsonOptions);
		}
		catch (JsonException exception)
		{
			reason = $"json_malformed:{exception.Message}";
			return false;
		}
		catch (NotSupportedException exception)
		{
			reason = $"json_unsupported:{exception.Message}";
			return false;
		}

		if (loaded is null)
		{
			reason = "null_data";
			return false;
		}

		if (!IsValidData(loaded, out string validationError) || !SaveChecksum.Verify(loaded))
		{
			reason = string.IsNullOrEmpty(validationError) ? "checksum_mismatch" : validationError;
			return false;
		}

		if (!SaveSchema.IsCompatible(loaded.SchemaVersion))
		{
			if (!SaveSchema.TryMigrate(loaded, out loaded))
			{
				reason = "no_migration";
				return false;
			}

			loaded.SchemaVersion = SaveSchema.Current;
			loaded.Checksum = SaveChecksum.Compute(loaded);
			migrated = true;
		}

		reason = string.Empty;
		return true;
	}

	private bool TryRestoreCandidate(
		int slot,
		string candidatePath,
		string savePath,
		out string reason)
	{
		string temporaryPath = $"{savePath}.recovery.tmp";
		if (!TryCopyTextFile(candidatePath, temporaryPath, out reason))
			return false;

		string corruptPath = string.Empty;
		if (FileAccess.FileExists(savePath))
		{
			if (!TryGetCorruptBackupPath(slot, out corruptPath, out reason) ||
				!TryRename(savePath, corruptPath, out reason))
			{
				TryRemoveFile(temporaryPath);
				return false;
			}
		}

		if (TryRename(temporaryPath, savePath, out reason))
			return true;

		TryRemoveFile(temporaryPath);
		if (corruptPath.Length > 0 &&
			!TryRename(corruptPath, savePath, out string rollbackError))
		{
			reason = $"{reason}; rollback_failed:{rollbackError}";
		}

		return false;
	}

	private bool TryWriteAtomicallyCore(string savePath, string json, out string reason)
	{
		string temporaryPath = $"{savePath}.tmp";
		string backupPath = $"{savePath}.bak";
		string backupTemporaryPath = $"{backupPath}.tmp";
		string displacedPath = $"{savePath}.swap";

		if (!TryWriteText(temporaryPath, json, out reason))
		{
			return false;
		}

		bool hadPreviousSave = FileAccess.FileExists(savePath);
		if (hadPreviousSave)
		{
			if (!TryCopyTextFile(savePath, backupTemporaryPath, out reason))
			{
				TryRemoveFile(temporaryPath);
				return false;
			}

			if (!TryRemoveFile(backupPath))
			{
				TryRemoveFile(temporaryPath);
				TryRemoveFile(backupTemporaryPath);
				reason = "previous_backup_remove_failed";
				return false;
			}

			if (!TryRename(backupTemporaryPath, backupPath, out reason))
			{
				TryRemoveFile(temporaryPath);
				TryRemoveFile(backupTemporaryPath);
				return false;
			}

			if (!TryRemoveFile(displacedPath) || !TryRename(savePath, displacedPath, out reason))
			{
				TryRemoveFile(temporaryPath);
				if (string.IsNullOrEmpty(reason))
				{
					reason = "save_displace_failed";
				}

				return false;
			}
		}

		if (TryRename(temporaryPath, savePath, out reason))
		{
			if (hadPreviousSave)
			{
				TryRemoveFile(displacedPath);
			}

			return true;
		}

		TryRemoveFile(temporaryPath);
		if (hadPreviousSave && !TryRename(displacedPath, savePath, out string rollbackError))
		{
			reason = $"{reason}; rollback_failed:{rollbackError}";
		}

		return false;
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

		if (!TryGetCorruptBackupPath(slot, out string backupPath, out reason))
			return false;
		return TryRename(savePath, backupPath, out reason);
	}

	private bool TryGetCorruptBackupPath(int slot, out string backupPath, out string reason)
	{
		for (int attempt = 0; attempt < 100; attempt++)
		{
			backupPath =
				$"{CorruptBackupPathPrefix}{slot}_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{attempt}.json";
			if (!FileAccess.FileExists(backupPath))
			{
				reason = string.Empty;
				return true;
			}
		}

		backupPath = string.Empty;
		reason = "backup_name_exhausted";
		return false;
	}
}
