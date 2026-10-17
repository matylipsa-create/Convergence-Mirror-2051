using Godot;
using System;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Sinerys.Core.Persistence;

namespace Sinerys.Tests;

public partial class SaveDataTestRunner : Node
{
	private static readonly JsonSerializerOptions TestJsonOptions = new()
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	private SaveManager _save = null!;
	private int _failures;
	private int _tests;

	public override void _Ready()
	{
		Callable.From(StartTests).CallDeferred();
	}

	private async void StartTests()
	{
		try
		{
			await RunTestsAsync();
		}
		catch (Exception exception)
		{
			_failures++;
			GD.PushError($"Save test runner failed: {exception}");
			GetTree().Quit(1);
		}
	}

	private async Task RunTestsAsync()
	{
		_save = GetNode<SaveManager>("/root/SaveManager");
		GD.Print("=== FASE 9 - SAVE DATA TESTS ===");
		GD.Print($"user:// data directory: {OS.GetUserDataDir()}");
		await RunTest("Round-trip save/load", TestRoundTrip);
		await YieldOneFrame();
		await RunTest("Save HMAC tampering is rejected", TestHmacTampering);
		await YieldOneFrame();
		await RunTest("Legacy migration and unsupported schema backup", TestSchemaMigrationAndBackup);
		await YieldOneFrame();
		await RunTest("Checksum mismatch is backed up", TestChecksumBackup);
		await YieldOneFrame();
		await RunTest("Corrupt primary recovers from the valid backup", TestBackupRecovery);
		await YieldOneFrame();
		await RunTest("Recovery skips corrupt backup and uses valid swap", TestSwapRecovery);
		await YieldOneFrame();
		await RunTest("Bonus stage progress persists", TestBonusStagePersistence);
		await YieldOneFrame();
		await RunTest("Slot locks are isolated by slot", TestSlotLocks);
		await YieldOneFrame();
		await RunTest("Overwrite keeps the previous save backup", TestAutomaticBackup);
		await YieldOneFrame();
		await RunTest("Delete removes the slot", TestDeleteSlot);

		GD.Print($"Save data tests: {_tests - _failures}/{_tests} passed.");
		GetTree().Quit(_failures == 0 ? 0 : 1);
	}

	private async Task YieldOneFrame()
	{
		await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
	}

	private async Task TestRoundTrip()
	{
		int slot = Slot(1);
		_save.DeleteSlot(slot);
		_save.ResetInMemory();
		_save.CurrentData.PlayerName = "Test Operator";
		_save.CurrentData.TotalCurrency = 500;
		_save.CurrentData.UnlockedBiomes.Add("Brazil_Coast");
		Assert(await _save.SaveGameAsync(slot), "Save failed.");

		_save.ResetInMemory();
		Assert(await _save.LoadGameAsync(slot), "Load failed.");
		Assert(_save.CurrentData.TotalCurrency == 500, "Currency did not round-trip.");
		Assert(_save.CurrentData.PlayerName == "Test Operator", "Player name did not round-trip.");
		Assert(_save.CurrentData.UnlockedBiomes.Contains("Brazil_Coast"), "Biome did not round-trip.");
		_save.DeleteSlot(slot);
	}

	private async Task TestHmacTampering()
	{
		int slot = Slot(12);
		_save.DeleteSlot(slot);
		_save.ResetInMemory();
		_save.CurrentData.TotalCurrency = 456;
		Assert(await _save.SaveGameAsync(slot), "Authenticated save failed.");

		string savePath = $"user://savegame_slot_{slot}.json";
		string storedContent = ReadTextFile(savePath);
		Assert(SaveAuthenticator.TryExtractPayload(
			storedContent, out string json, out bool isAuthenticated, out string error),
			$"Saved HMAC could not be verified: {error}");
		Assert(isAuthenticated, "Save did not contain an HMAC.");

		GameSaveData? data = JsonSerializer.Deserialize<GameSaveData>(json, TestJsonOptions);
		GameSaveData validData = data ?? throw new InvalidOperationException("Save payload could not be deserialized.");
		validData.TotalCurrency++;
		validData.Checksum = SaveChecksum.Compute(validData);
		string tamperedJson = JsonSerializer.Serialize(validData, TestJsonOptions);
		WriteRawSaveFile(slot, $"{tamperedJson}\n#HMAC:{SaveAuthenticator.ComputeHmac(json)}");

		Assert(!await _save.LoadGameAsync(slot), "Tampered save loaded successfully.");
		Assert(!_save.SlotExists(slot), "Tampered save remained in the active slot.");
		RemoveCorruptBackup(slot);
	}

	private async Task TestSchemaMigrationAndBackup()
	{
		GameSaveData legacy = new() { SchemaVersion = "1.0" };
		legacy.Checksum = SaveChecksum.Compute(legacy);
		Assert(SaveSchema.TryMigrate(legacy, out GameSaveData migrated), "Legacy schema did not migrate.");
		Assert(migrated.SchemaVersion == SaveSchema.Current, "Migrated schema version is incorrect.");

		int slot = Slot(2);
		_save.DeleteSlot(slot);
		GameSaveData unsupported = new() { SchemaVersion = "99.0.0" };
		unsupported.Checksum = SaveChecksum.Compute(unsupported);
		WriteSaveFile(slot, unsupported);
		Assert(!await _save.LoadGameAsync(slot), "Unsupported schema unexpectedly loaded.");
		Assert(!_save.SlotExists(slot), "Unsupported save was not moved out of the slot.");
		RemoveCorruptBackup(slot);

		int malformedSlot = Slot(9);
		_save.DeleteSlot(malformedSlot);
		WriteRawSaveFile(malformedSlot, "{ malformed-json");
		Assert(!await _save.LoadGameAsync(malformedSlot), "Malformed JSON unexpectedly loaded.");
		Assert(!_save.SlotExists(malformedSlot), "Malformed save was not moved out of the slot.");
		RemoveCorruptBackup(malformedSlot);
	}

	private async Task TestChecksumBackup()
	{
		int slot = Slot(3);
		_save.DeleteSlot(slot);
		GameSaveData corrupted = new() { TotalCurrency = 123 };
		corrupted.Checksum = new string('0', 64);
		WriteSaveFile(slot, corrupted);
		Assert(!await _save.LoadGameAsync(slot), "Save with an invalid checksum loaded.");
		Assert(!_save.SlotExists(slot), "Corrupt save remained in the active slot.");
		RemoveCorruptBackup(slot);
	}

	private async Task TestBackupRecovery()
	{
		int slot = Slot(10);
		_save.DeleteSlot(slot);
		_save.ResetInMemory();
		_save.CurrentData.TotalCurrency = 321;
		Assert(await _save.SaveGameAsync(slot), "Source save failed.");
		string savePath = $"user://savegame_slot_{slot}.json";
		string validJson = ReadTextFile(savePath);
		WriteRawSaveFile(slot, "{ malformed-primary");
		WriteTextFile($"{savePath}.bak", validJson);

		_save.ResetInMemory();
		Assert(await _save.LoadGameAsync(slot), "Valid backup was not recovered.");
		Assert(_save.CurrentData.TotalCurrency == 321, "Recovered currency did not match the backup.");
		Assert(_save.SlotExists(slot), "Recovered save was not restored to the primary path.");
		_save.DeleteSlot(slot);
		RemoveCorruptBackup(slot);
	}

	private async Task TestSwapRecovery()
	{
		int slot = Slot(11);
		_save.DeleteSlot(slot);
		_save.ResetInMemory();
		_save.CurrentData.TotalCurrency = 654;
		Assert(await _save.SaveGameAsync(slot), "Source save failed.");
		string savePath = $"user://savegame_slot_{slot}.json";
		string validJson = ReadTextFile(savePath);
		WriteRawSaveFile(slot, "{ malformed-primary");
		WriteTextFile($"{savePath}.bak", "{ malformed-backup");
		WriteTextFile($"{savePath}.swap", validJson);

		_save.ResetInMemory();
		Assert(await _save.LoadGameAsync(slot), "Valid swap was not recovered.");
		Assert(_save.CurrentData.TotalCurrency == 654, "Recovered currency did not match the swap.");
		_save.DeleteSlot(slot);
		RemoveCorruptBackup(slot);
	}

	private async Task TestBonusStagePersistence()
	{
		int slot = Slot(4);
		_save.DeleteSlot(slot);
		_save.ResetInMemory();
		_save.CurrentData.TotalCurrency = 1_250;
		_save.CurrentData.PowerUpsInventory["phase_dash"] = 2;
		_save.CurrentData.MissionScores["bonus_stage_01"] = 9_500;
		Assert(await _save.SaveGameAsync(slot), "Bonus stage save failed.");

		_save.ResetInMemory();
		Assert(await _save.LoadGameAsync(slot), "Bonus stage load failed.");
		Assert(_save.CurrentData.TotalCurrency == 1_250, "Bonus currency did not persist.");
		Assert(_save.CurrentData.PowerUpsInventory.TryGetValue("phase_dash", out int quantity) && quantity == 2,
			"Power-up inventory did not persist.");
		Assert(_save.CurrentData.MissionScores.TryGetValue("bonus_stage_01", out int score) && score == 9_500,
			"Bonus stage score did not persist.");
		_save.DeleteSlot(slot);
	}

	private async Task TestSlotLocks()
	{
		MethodInfo method = typeof(SaveManager).GetMethod(
			"GetSlotLock", BindingFlags.Instance | BindingFlags.NonPublic) ??
			throw new InvalidOperationException("Per-slot lock accessor was not found.");
		SemaphoreSlim firstSlotLock = (SemaphoreSlim)method.Invoke(_save, new object[] { Slot(5) })!;
		SemaphoreSlim sameSlotLock = (SemaphoreSlim)method.Invoke(_save, new object[] { Slot(5) })!;
		SemaphoreSlim otherSlotLock = (SemaphoreSlim)method.Invoke(_save, new object[] { Slot(6) })!;
		Assert(ReferenceEquals(firstSlotLock, sameSlotLock), "Same slot did not reuse its lock.");
		Assert(!ReferenceEquals(firstSlotLock, otherSlotLock), "Different slots share one lock.");

		_save.DeleteSlot(Slot(5));
		_save.ResetInMemory();
		_save.CurrentData.TotalCurrency = 10;
		Task<bool> firstWrite = _save.SaveGameAsync(Slot(5));
		_save.CurrentData.TotalCurrency = 20;
		Task<bool> secondWrite = _save.SaveGameAsync(Slot(5));
		bool[] results = await Task.WhenAll(firstWrite, secondWrite);
		Assert(results[0] && results[1], "Concurrent saves did not both complete.");
		_save.DeleteSlot(Slot(5));
	}

	private async Task TestAutomaticBackup()
	{
		int slot = Slot(7);
		_save.DeleteSlot(slot);
		_save.ResetInMemory();
		_save.CurrentData.TotalCurrency = 100;
		Assert(await _save.SaveGameAsync(slot), "Initial save failed.");

		_save.CurrentData.TotalCurrency = 250;
		Assert(await _save.SaveGameAsync(slot), "Overwrite save failed.");
		string backupPath = $"user://savegame_slot_{slot}.json.bak";
		Assert(FileAccess.FileExists(backupPath), "Previous save backup was not created.");
		using FileAccess? backup = FileAccess.Open(backupPath, FileAccess.ModeFlags.Read);
		if (backup is null)
		{
			throw new InvalidOperationException("Previous save backup could not be opened.");
		}

		Assert(SaveAuthenticator.TryExtractPayload(
			backup.GetAsText(), out string backupJson, out bool isAuthenticated, out string error),
			$"Backup HMAC could not be verified: {error}");
		Assert(isAuthenticated, "Backup did not contain an HMAC.");
		GameSaveData? previous = JsonSerializer.Deserialize<GameSaveData>(backupJson, TestJsonOptions);
		Assert(previous is not null && previous.TotalCurrency == 100,
			"Backup did not preserve the previous save contents.");
		_save.DeleteSlot(slot);
	}

	private async Task TestDeleteSlot()
	{
		int slot = Slot(8);
		_save.DeleteSlot(slot);
		_save.ResetInMemory();
		_save.CurrentData.TotalCurrency = 42;
		Assert(await _save.SaveGameAsync(slot), "Save before delete failed.");
		Assert(_save.DeleteSlot(slot), "DeleteSlot returned false for an existing slot.");
		Assert(!_save.SlotExists(slot), "Deleted slot still exists.");

		string backupPath = $"user://savegame_slot_{slot}.json.bak";
		WriteTextFile(backupPath, "{}");
		Assert(_save.DeleteSlot(slot), "Backup-only slot was not deleted.");
		Assert(!FileAccess.FileExists(backupPath), "Backup-only save file remained after deletion.");
	}

	private static int Slot(int offset)
	{
		return 30_000 + (int)(OS.GetProcessId() % 10_000) * 10 + offset;
	}

	private static void WriteSaveFile(int slot, GameSaveData data)
	{
		WriteRawSaveFile(slot, JsonSerializer.Serialize(data, TestJsonOptions));
	}

	private static void WriteRawSaveFile(int slot, string json)
	{
		WriteTextFile($"user://savegame_slot_{slot}.json", json);
	}

	private static string ReadTextFile(string path)
	{
		using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Read);
		if (file is null)
			throw new InvalidOperationException($"Could not read test save {path}.");
		return file.GetAsText();
	}

	private static void WriteTextFile(string path, string json)
	{
		using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
		if (file is null)
		{
			throw new InvalidOperationException($"Could not create test save {path}: {FileAccess.GetOpenError()}.");
		}

		file.StoreString(json);
		file.Flush();
	}

	private static void RemoveCorruptBackup(int slot)
	{
		DirAccess? directory = DirAccess.Open("user://");
		if (directory is null)
		{
			return;
		}

		string prefix = $"corrupt_backup_{slot}_";
		foreach (string fileName in directory.GetFiles())
		{
			if (fileName.StartsWith(prefix, StringComparison.Ordinal))
			{
				DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath($"user://{fileName}"));
			}
		}
	}

	private async Task RunTest(string name, Func<Task> test)
	{
		_tests++;
		GD.Print($"=== INICIANDO TEST {_tests}: {name} ===");
		try
		{
			await test();
			GD.Print($"PASS: {name}");
			GD.Print($"=== TEST {_tests} COMPLETADO ===");
		}
		catch (Exception exception)
		{
			_failures++;
			GD.PushError($"FAIL: {name}: {exception}");
			GD.Print($"=== TEST {_tests} FALLIDO ===");
		}
	}

	private static void Assert(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException(message);
		}
	}
}
