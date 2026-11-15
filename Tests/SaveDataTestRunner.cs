using Godot;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Convergence.Binders;
using Convergence.Core;
using Convergence.UI;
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
		await RunTest("Character creator and shop UI load", TestCharacterAndShopUi);
		await YieldOneFrame();
		await RunTest("Shop purchase transaction", TestShopPurchase);
		await YieldOneFrame();
		await RunTest("JSON Synapse asynchronous save", TestJsonSynapseSave);
		await YieldOneFrame();
		await RunTest("Legacy migration and unsupported schema backup", TestSchemaMigrationAndBackup);
		await YieldOneFrame();
		await RunTest("Checksum mismatch is backed up", TestChecksumBackup);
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
		_save.CurrentData.AegisColor = "tech_cyan";
		_save.CurrentData.PilotStyle = "recon";
		_save.CurrentData.TotalCurrency = 500;
		_save.CurrentData.UnlockedBiomes.Add("Brazil_Coast");
		Assert(await _save.SaveGameAsync(slot), "Save failed.");

		_save.ResetInMemory();
		Assert(await _save.LoadGameAsync(slot), "Load failed.");
		Assert(_save.CurrentData.TotalCurrency == 500, "Currency did not round-trip.");
		Assert(_save.CurrentData.PlayerName == "Test Operator", "Player name did not round-trip.");
		Assert(_save.CurrentData.AegisColor == "tech_cyan", "AEGIS color did not round-trip.");
		Assert(_save.CurrentData.PilotStyle == "recon", "Pilot style did not round-trip.");
		Assert(_save.CurrentData.UnlockedBiomes.Contains("Brazil_Coast"), "Biome did not round-trip.");
		_save.DeleteSlot(slot);
	}

	private async Task TestShopPurchase()
	{
		int slot = Slot(11);
		_save.DeleteSlot(slot);
		GameSaveData previousData = CloneData(_save.CurrentData);
		try
		{
			_save.ResetInMemory();
			_save.CurrentData.PlayerName = "Shop Test";
			_save.CurrentData.TotalCurrency = 100;

			ShopPurchaseResult firstPurchase =
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("ammo_basic", 35, 2, slot);
			Assert(firstPurchase == ShopPurchaseResult.Purchased, "Affordable shop purchase failed.");
			Assert(_save.CurrentData.TotalCurrency == 65, "Shop purchase deducted the wrong number of points.");
			Assert(
				_save.CurrentData.PowerUpsInventory.TryGetValue("shop_item:ammo_basic", out int firstCount) &&
				firstCount == 1,
				"Purchased item was not added to the inventory.");

			Assert(await _save.LoadGameAsync(slot), "Shop purchase could not be reloaded.");
			Assert(_save.CurrentData.TotalCurrency == 65, "Shop purchase points did not persist.");
			Assert(
				_save.CurrentData.PowerUpsInventory.TryGetValue("shop_item:ammo_basic", out firstCount) &&
				firstCount == 1,
				"Purchased inventory did not persist.");

			ShopPurchaseResult secondPurchase =
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("ammo_basic", 35, 2, slot);
			Assert(secondPurchase == ShopPurchaseResult.Purchased, "Purchase within remaining stock failed.");
			ShopPurchaseResult soldOut =
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("ammo_basic", 35, 2, slot);
			Assert(soldOut == ShopPurchaseResult.OutOfStock, "Shop stock limit was not enforced.");
			ShopPurchaseResult unaffordable =
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("ammo_rifle", 1_000, 2, slot);
			Assert(unaffordable == ShopPurchaseResult.InsufficientFunds,
				"Shop allowed a purchase without enough points.");
			Assert(_save.CurrentData.TotalCurrency == 30, "Rejected shop purchases changed the balance.");
		}
		finally
		{
			_save.DeleteSlot(slot);
			_save.ResetInMemory();
			CopyData(_save.CurrentData, previousData);
		}
	}

	private async Task TestCharacterAndShopUi()
	{
		PackedScene creatorScene = GD.Load<PackedScene>("res://Scenes/UI/CharacterCreator.tscn")
			?? throw new InvalidOperationException("Character creator scene could not be loaded.");
		var creator = creatorScene.Instantiate<CharacterCreatorController>();
		var shop = new ShopUI { Name = "ShopUITest" };
		var binder = new AegisAssemblyBinder { Name = "AegisColorTest" };
		string previousColor = _save.CurrentData.AegisColor;
		try
		{
			_save.CurrentData.AegisColor = "tech_cyan";
			AddChild(creator);
			Assert(
				creator.GetNode<OptionButton>("Card/Contents/AegisColorSelector").ItemCount == 4,
				"Character creator did not populate the AEGIS color choices.");
			Assert(
				creator.GetNode<OptionButton>("Card/Contents/PilotStyleSelector").ItemCount == 4,
				"Character creator did not populate the pilot style choices.");

			AddChild(shop);
			Assert(shop.CatalogItemCount == 6, "Shop UI did not load all catalog items.");

			AddChild(binder);
			ShaderMaterial torsoMaterial = binder.GetNode<MeshInstance3D>("torso").MaterialOverride
				as ShaderMaterial
				?? throw new InvalidOperationException("AEGIS torso material was not created.");
			Assert(
				torsoMaterial.GetShaderParameter("albedo_color").AsColor() ==
				new Color(0.0f, 229.0f / 255.0f, 1.0f),
				"Selected AEGIS color was not applied to the primary chassis material.");
		}
		finally
		{
			_save.CurrentData.AegisColor = previousColor;
			if (creator.IsInsideTree())
				creator.QueueFree();
			else
				creator.Free();
			if (shop.IsInsideTree())
				shop.QueueFree();
			else
				shop.Free();
			if (binder.IsInsideTree())
				binder.QueueFree();
			else
				binder.Free();
		}
		await YieldOneFrame();
	}

	private async Task TestJsonSynapseSave()
	{
		int slot = Slot(10);
		JsonSynapseAgent agent = (AIOrchestrator.Instance
			?? throw new InvalidOperationException("AIOrchestrator autoload was not initialized."))
			.GetNode<JsonSynapseAgent>("JsonSynapseAgent");

		try
		{
			_save.DeleteSlot(slot);
			_save.ResetInMemory();
			_save.CurrentData.PlayerName = "Synapse Operator";
			_save.CurrentData.TotalCurrency = 875;

			Assert(await agent.SaveAsync(slot), "JSON Synapse save failed.");
			Assert(_save.SlotExists(slot), "JSON Synapse did not create the save slot.");
			Assert(await _save.LoadGameAsync(slot), "JSON Synapse save could not be loaded.");
			Assert(_save.CurrentData.PlayerName == "Synapse Operator",
				"JSON Synapse did not persist the player name.");
			Assert(_save.CurrentData.TotalCurrency == 875,
				"JSON Synapse did not persist the currency.");
		}
		finally
		{
			_save.DeleteSlot(slot);
		}
	}

	private async Task TestSchemaMigrationAndBackup()
	{
		GameSaveData oldest = new() { SchemaVersion = "1.0" };
		oldest.Checksum = SaveChecksum.Compute(oldest);
		Assert(SaveChecksum.Verify(oldest), "Version 1.0 legacy checksum did not verify.");
		Assert(SaveSchema.TryMigrate(oldest, out GameSaveData oldestMigrated),
			"Version 1.0 save did not migrate through supported schemas.");
		Assert(oldestMigrated.SchemaVersion == SaveSchema.Current,
			"Version 1.0 save did not reach the current schema.");

		GameSaveData legacy = new() { SchemaVersion = "1.0.0" };
		legacy.Checksum = SaveChecksum.Compute(legacy);
		Assert(SaveChecksum.Verify(legacy), "Legacy save checksum did not verify.");
		Assert(SaveSchema.TryMigrate(legacy, out GameSaveData migrated), "Legacy schema did not migrate.");
		Assert(migrated.SchemaVersion == SaveSchema.Current, "Migrated schema version is incorrect.");
		Assert(migrated.AegisColor == "steel_blue", "Legacy save did not receive the default AEGIS color.");
		Assert(migrated.PilotStyle == "vanguard", "Legacy save did not receive the default pilot style.");

		int legacySlot = Slot(12);
		_save.DeleteSlot(legacySlot);
		GameSaveData persistedLegacy = new() { SchemaVersion = "1.0.0", TotalCurrency = 240 };
		persistedLegacy.Checksum = SaveChecksum.Compute(persistedLegacy);
		WriteSaveFile(legacySlot, persistedLegacy);
		Assert(await _save.LoadGameAsync(legacySlot), "Legacy save was not upgraded during load.");
		Assert(_save.CurrentData.SchemaVersion == SaveSchema.Current, "Legacy save schema was not upgraded.");
		Assert(_save.CurrentData.TotalCurrency == 240, "Legacy save data was not preserved.");
		_save.DeleteSlot(legacySlot);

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

		GameSaveData? previous = JsonSerializer.Deserialize<GameSaveData>(backup.GetAsText(), TestJsonOptions);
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
	}

	private static int Slot(int offset)
	{
		return 30_000 + (int)(OS.GetProcessId() % 10_000) * 10 + offset;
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
			MasterVolume = source.MasterVolume,
			MantisVisionEnabled = source.MantisVisionEnabled,
			ReduceMotion = source.ReduceMotion,
			HapticFeedback = source.HapticFeedback
		};
	}

	private static void CopyData(GameSaveData destination, GameSaveData source)
	{
		destination.SchemaVersion = source.SchemaVersion;
		destination.LastSavedTimestamp = source.LastSavedTimestamp;
		destination.Checksum = source.Checksum;
		destination.PlayerName = source.PlayerName;
		destination.AegisColor = source.AegisColor;
		destination.PilotStyle = source.PilotStyle;
		destination.CompletedMissions = source.CompletedMissions;
		destination.UnlockedBiomes = new List<string>(source.UnlockedBiomes);
		destination.MissionScores = new Dictionary<string, int>(source.MissionScores);
		destination.TotalCurrency = source.TotalCurrency;
		destination.PowerUpsInventory = new Dictionary<string, int>(source.PowerUpsInventory);
		destination.MasterVolume = source.MasterVolume;
		destination.MantisVisionEnabled = source.MantisVisionEnabled;
		destination.ReduceMotion = source.ReduceMotion;
		destination.HapticFeedback = source.HapticFeedback;
	}

	private static void WriteSaveFile(int slot, GameSaveData data)
	{
		WriteRawSaveFile(slot, JsonSerializer.Serialize(data, TestJsonOptions));
	}

	private static void WriteRawSaveFile(int slot, string json)
	{
		string path = $"user://savegame_slot_{slot}.json";
		using FileAccess? file = FileAccess.Open(path, FileAccess.ModeFlags.Write);
		if (file is null)
		{
			throw new InvalidOperationException($"Could not create test save {path}.");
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
