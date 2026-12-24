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
using ConquerOfDarkness;
using ConquerOfDarkness.Data;
using ConquerOfDarkness.Equipment;
using Convergence.Modes.Horde;
using Sinerys.Core.Persistence;
using Sinerys.Vision.Core;
using Sinerys.Vision.Visuals.PointLineSystem;
using Sinerys.Vision.World;
using IOFile = System.IO.File;

namespace Sinerys.Tests;

public partial class SaveDataTestRunner : Node
{
	private static readonly JsonSerializerOptions TestJsonOptions = new()
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase
	};

	private static readonly JsonSerializerOptions SaveJsonOptions = new()
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true
	};

	private SaveManager _save = null!;
	private int _failures;
	private int _tests;
	private byte[]? _slotOneContents;
	private byte[]? _slotOneBackupContents;
	private bool _slotOneExisted;
	private bool _slotOneBackupExisted;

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
		CaptureSlotOneFiles();
		try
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
			await RunTest("Shop consumables are capped, persisted, and applied in gameplay", TestShopConsumables);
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
			await YieldOneFrame();
			await RunTest("AlluvionSnapshot sanitization", TestAlluvionSnapshotSanitize);
			await YieldOneFrame();
			await RunTest("AlluvionSaveData persistence and legacy fallback", TestAlluvionSaveData);
		}
		finally
		{
			RestoreSlotOneFiles();
		}

		GD.Print($"Save data tests: {_tests - _failures}/{_tests} passed.");
		GetTree().Quit(_failures == 0 ? 0 : 1);
	}

	private void CaptureSlotOneFiles()
	{
		string slotPath = ProjectSettings.GlobalizePath("user://savegame_slot_1.json");
		string backupPath = $"{slotPath}.bak";
		_slotOneExisted = IOFile.Exists(slotPath);
		_slotOneBackupExisted = IOFile.Exists(backupPath);
		_slotOneContents = _slotOneExisted ? IOFile.ReadAllBytes(slotPath) : null;
		_slotOneBackupContents = _slotOneBackupExisted ? IOFile.ReadAllBytes(backupPath) : null;
	}

	private void RestoreSlotOneFiles()
	{
		RestoreFile("user://savegame_slot_1.json", _slotOneExisted, _slotOneContents);
		RestoreFile("user://savegame_slot_1.json.bak", _slotOneBackupExisted, _slotOneBackupContents);
	}

	private static void RestoreFile(string userPath, bool existed, byte[]? contents)
	{
		string path = ProjectSettings.GlobalizePath(userPath);
		if (existed)
		{
			IOFile.WriteAllBytes(
				path,
				contents ?? throw new InvalidOperationException($"Missing captured contents for '{userPath}'."));
		}
		else if (IOFile.Exists(path))
		{
			IOFile.Delete(path);
		}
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
		_save.CurrentData.Alluvion = new AlluvionSaveData
		{
			Intensity = 0.8f,
			DirX = 0.6f,
			DirY = 0.8f,
			Decay = 0.25f
		};
		Assert(await _save.SaveGameAsync(slot), "Save failed.");

		_save.ResetInMemory();
		Assert(await _save.LoadGameAsync(slot), "Load failed.");
		Assert(_save.CurrentData.TotalCurrency == 500, "Currency did not round-trip.");
		Assert(_save.CurrentData.PlayerName == "Test Operator", "Player name did not round-trip.");
		Assert(_save.CurrentData.AegisColor == "tech_cyan", "AEGIS color did not round-trip.");
		Assert(_save.CurrentData.PilotStyle == "recon", "Pilot style did not round-trip.");
		Assert(_save.CurrentData.UnlockedBiomes.Contains("Brazil_Coast"), "Biome did not round-trip.");
		Assert(_save.CurrentData.Alluvion.Intensity == 0.8f, "Alluvion intensity did not round-trip.");
		Assert(_save.CurrentData.Alluvion.DirX == 0.6f && _save.CurrentData.Alluvion.DirY == 0.8f,
			"Alluvion direction did not round-trip.");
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
			_save.CurrentData.TotalCurrency = 1_000;

			ShopPurchaseResult firstPurchase =
				await LootRewardManager.Instance.TryPurchaseShopItemAsync(
					"upgrade_damage_basic", 150, 1, slot);
			Assert(firstPurchase == ShopPurchaseResult.Purchased, "Affordable shop purchase failed.");
			Assert(_save.CurrentData.TotalCurrency == 850, "Shop purchase deducted the wrong number of points.");
			Assert(
				_save.CurrentData.PowerUpsInventory.TryGetValue("shop_item:upgrade_damage_basic", out int firstCount) &&
				firstCount == 1,
				"Purchased item was not added to the inventory.");

			Assert(await _save.LoadGameAsync(slot), "Shop purchase could not be reloaded.");
			Assert(_save.CurrentData.TotalCurrency == 850, "Shop purchase points did not persist.");
			Assert(
				_save.CurrentData.PowerUpsInventory.TryGetValue("shop_item:upgrade_damage_basic", out firstCount) &&
				firstCount == 1,
				"Purchased inventory did not persist.");

			ShopPurchaseResult secondPurchase =
				await LootRewardManager.Instance.TryPurchaseShopItemAsync(
					"upgrade_damage_basic", 150, 1, slot);
			Assert(secondPurchase == ShopPurchaseResult.OutOfStock, "Permanent upgrade stock was not enforced.");

			string[] medkitIds = { "medkit_small", "medkit_large" };
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync(
					"medkit_small", 50, 8, slot, medkitIds, 3) == ShopPurchaseResult.Purchased,
				"First small medkit purchase failed.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync(
					"medkit_small", 50, 8, slot, medkitIds, 3) == ShopPurchaseResult.Purchased,
				"Second small medkit purchase failed.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync(
					"medkit_large", 150, 4, slot, medkitIds, 3) == ShopPurchaseResult.Purchased,
				"Large medkit purchase failed before reaching shared capacity.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync(
					"medkit_large", 150, 4, slot, medkitIds, 3) == ShopPurchaseResult.OutOfStock,
				"Shared medkit capacity was not enforced.");
			Assert(
				await LootRewardManager.Instance.TryConsumeShopItemAsync("medkit_small", slot),
				"Medkit consumption transaction failed.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync(
					"medkit_large", 150, 4, slot, medkitIds, 3) == ShopPurchaseResult.Purchased,
				"Medkit capacity was not restored after consumption.");

			ShopPurchaseResult unaffordable =
				await LootRewardManager.Instance.TryPurchaseShopItemAsync(
					"upgrade_damage_rifle", 2_000, 1, slot);
			Assert(unaffordable == ShopPurchaseResult.InsufficientFunds,
				"Shop allowed a purchase without enough points.");
			Assert(_save.CurrentData.TotalCurrency == 450, "Rejected shop purchases changed the balance.");
		}
		finally
		{
			_save.DeleteSlot(slot);
			_save.ResetInMemory();
			CopyData(_save.CurrentData, previousData);
		}
	}

	private async Task TestShopConsumables()
	{
		int slot = Slot(13);
		GameSaveData previousData = CloneData(_save.CurrentData);
		PlayerController? player = null;
		PlayerController? unarmoredPlayer = null;
		Node3D? lootRoot = null;
		try
		{
			_save.ResetInMemory();
			_save.CurrentData.PlayerName = "Consumable Test";
			_save.CurrentData.TotalCurrency = 1_200;
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("medkit_small", 50, 8, slot) ==
				ShopPurchaseResult.Purchased,
				"Small medkit purchase failed.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("armor_patch", 100, 2, slot) ==
				ShopPurchaseResult.Purchased,
				"First armor patch purchase failed.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("armor_patch", 100, 2, slot) ==
				ShopPurchaseResult.Purchased,
				"Second armor patch purchase failed.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("medkit_large", 150, 4, slot) ==
				ShopPurchaseResult.Purchased,
				"Large medkit purchase failed.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("upgrade_damage_basic", 150, 1, slot) ==
				ShopPurchaseResult.Purchased,
				"Basic damage upgrade purchase failed.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("upgrade_damage_rifle", 300, 1, slot) ==
				ShopPurchaseResult.Purchased,
				"Rifle damage upgrade purchase failed.");
			Assert(
				await LootRewardManager.Instance.TryPurchaseShopItemAsync("upgrade_lidar_range", 200, 1, slot) ==
				ShopPurchaseResult.Purchased,
				"LIDAR range upgrade purchase failed.");

			PackedScene playerScene = GD.Load<PackedScene>("res://Scenes/Player/Player.tscn")
				?? throw new InvalidOperationException("Player scene could not be loaded.");
			player = playerScene.Instantiate<PlayerController>();
			AddChild(player);
			await YieldOneFrame();
			player.ApplyDamage(50.0f);
			WeaponController weapon = player.GetNode<WeaponController>(
				"CameraPivot/Camera3D/WeaponController");
			TacticalLidarScanner lidar = player.GetNode<TacticalLidarScanner>("TacticalLidarScanner");
			float coreDamageMultiplier = AegisCoreSystem.GetProfile(
				GetNode<PlayerProgressStore>("/root/PlayerProgressStore")
					.CurrentProgress.CoreMutagenProfile).DamageMultiplier;
			float expectedWeaponDamage = 24.0f *
				coreDamageMultiplier *
				GlobalManager.Instance.GetPermanentDamageMultiplier() *
				1.25f;
			Assert(Mathf.IsEqualApprox(expectedWeaponDamage, weapon.Damage),
				"Permanent damage upgrades were not applied to the weapon.");
			Assert(Mathf.IsEqualApprox(36.0f, lidar.ScanRange),
				"Permanent LIDAR upgrade did not increase scan range by 20%.");
			Assert(player.CurrentMedkits == 2, "Player did not load both purchased medkits.");
			float healthBeforeMedkit = player.Health;
			Assert(player.UseMedkit(), "Player could not begin medkit use.");
			Assert(player.IsUsingMedkit, "Medkit use did not enter its timed state.");
			await ToSignal(GetTree().CreateTimer(3.0f), Godot.Timer.SignalName.Timeout);
			Assert(!player.IsUsingMedkit, "Medkit use did not finish after two seconds.");
			Assert(
				Mathf.IsEqualApprox(player.Health, Mathf.Min(player.MaxHealth, healthBeforeMedkit + 25.0f)),
				"Small medkit did not restore 25 HP.");
			Assert(player.CurrentMedkits == 1, "The remaining large medkit was not preserved.");

			player.UseArmorPatch();
			for (int attempt = 0; attempt < 60 && player.ArmorPatchTimeRemaining <= 0.0f; attempt++)
				await YieldOneFrame();
			Assert(player.ArmorPatchTimeRemaining > 9.0f,
				"Armor patch did not activate for its configured duration.");
			Assert(player.CurrentArmorPatches == 1, "The remaining armor patch was not preserved.");

			unarmoredPlayer = playerScene.Instantiate<PlayerController>();
			AddChild(unarmoredPlayer);
			await YieldOneFrame();
			float patchedHealth = player.Health;
			float unarmoredHealth = unarmoredPlayer.Health;
			player.ApplyDamage(20.0f);
			unarmoredPlayer.ApplyDamage(20.0f);
			float patchedDamage = patchedHealth - player.Health;
			float unarmoredDamage = unarmoredHealth - unarmoredPlayer.Health;
			Assert(
				unarmoredDamage > 0.0f &&
				Mathf.IsEqualApprox(patchedDamage, unarmoredDamage * 0.75f),
				"Active armor patch did not reduce incoming damage by 25%.");

			lootRoot = new Node3D { Name = "ConsumableSynergyTestLootRoot" };
			AddChild(lootRoot);
			var lootSystem = new HordeLootAndScoringSystem { Name = "ConsumableSynergyTestHordeLoot" };
			lootRoot.AddChild(lootSystem);
			lootSystem.InitializeSynapse();
			for (int kill = 0; kill < 15; kill++)
				lootSystem.OnEnemyKilled(0, Vector3.Zero);
			Assert(lootSystem.HasPassive("IronSkin"), "IronSkin did not unlock at a 15-kill streak.");

			player.MaxHealth = 200.0f;
			player.SetInsideBreach(true);
			player.ApplyDamage(40.0f);
			float healthBeforeIronSkinMedkit = player.Health;
			Assert(player.UseMedkit(), "Player could not use the remaining large medkit.");
			await ToSignal(GetTree().CreateTimer(3.0f), Godot.Timer.SignalName.Timeout);
			Assert(
				Mathf.IsEqualApprox(player.Health, healthBeforeIronSkinMedkit + 90.0f),
				"IronSkin did not increase medkit healing by 20%.");
			Assert(player.CurrentMedkits == 0, "Large medkit remained in inventory after use.");

			player.UseArmorPatch();
			for (int attempt = 0; attempt < 60 && player.ArmorPatchTimeRemaining < 14.5f; attempt++)
				await YieldOneFrame();
			Assert(player.ArmorPatchTimeRemaining > 14.0f,
				"IronSkin did not extend armor patch duration to 15 seconds.");
		}
		finally
		{
			if (player is not null && GodotObject.IsInstanceValid(player))
				player.QueueFree();
			if (unarmoredPlayer is not null && GodotObject.IsInstanceValid(unarmoredPlayer))
				unarmoredPlayer.QueueFree();
			if (lootRoot is not null && GodotObject.IsInstanceValid(lootRoot))
				lootRoot.QueueFree();
			await YieldOneFrame();
			_save.DeleteSlot(slot);
			_save.ResetInMemory();
			CopyData(_save.CurrentData, previousData);
		}
	}

	private async Task TestCharacterAndShopUi()
	{
		TestAegisAssemblyRules();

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
				creator.GetNode<OptionButton>("Card/Contents/AegisColorSelector").ItemCount == 7,
				"Character creator did not populate the AEGIS color choices.");
			Assert(
				creator.GetNode<OptionButton>("Card/Contents/PilotStyleSelector").ItemCount == 4,
				"Character creator did not populate the pilot style choices.");

			AddChild(shop);
			Assert(shop.CatalogItemCount == 6, "Shop UI did not load all catalog items.");

			AddChild(binder);
			for (int frame = 0; frame < 120 && !binder.IsAssemblyComplete; frame++)
			{
				await YieldOneFrame();
			}
			Assert(binder.IsAssemblyComplete, "AEGIS assembly did not finish its incremental work plan.");
			Assert(
				binder.MaxPartsCreatedInCycle <= AegisAssemblyBinder.MaxPartsPerCycle &&
				binder.LastCyclePartsCreated <= AegisAssemblyBinder.MaxPartsPerCycle,
				"AEGIS assembly exceeded its five-part cycle budget.");
			Assert(binder.GetNodeOrNull<MeshInstance3D>("torso") is not null,
				"AEGIS chassis catalog did not create its torso mesh.");

			PlayerProgressData progress = GetNode<PlayerProgressStore>(
				"/root/PlayerProgressStore").CurrentProgress;
			Dictionary<AegisCustomizationSlot, string> effectiveLoadout =
				AegisCustomizationManager.GetEffectiveLoadout(
					progress.EquippedAegisPieces,
					progress.AegisArchetype);
			foreach ((AegisCustomizationSlot slot, string pieceId) in effectiveLoadout)
			{
				Assert(
					binder.GetNodeOrNull<MeshInstance3D>($"Loadout_{slot}_{pieceId}") is not null,
					$"AEGIS loadout slot '{slot}' did not create its preview mesh.");
			}
			int expectedGeneratedParts =
				15 + effectiveLoadout.Count + (effectiveLoadout.ContainsKey(AegisCustomizationSlot.Arms) ? 1 : 0);
			Assert(binder.GeneratedPartCount == expectedGeneratedParts,
				"AEGIS preview did not assemble every chassis and loadout visual.");
			Assert(binder.CurrentDecision.HasShapeCatalog &&
				   binder.CurrentDecision.HasArtPalette &&
				   binder.CurrentDecision.HasSavedProgress,
				"AEGIS assembly rules did not recognize the loaded catalogs and progress.");

			ShaderMaterial torsoMaterial = binder.GetNode<MeshInstance3D>("torso").MaterialOverride
				as ShaderMaterial
				?? throw new InvalidOperationException("AEGIS torso material was not created.");
			Assert(
				torsoMaterial.GetShaderParameter("albedo_color").AsColor() ==
				new Color(0.0f, 229.0f / 255.0f, 1.0f),
				"Selected AEGIS color was not applied to the primary chassis material.");

			binder.RefreshAssembly();
			for (int frame = 0; frame < 120 && !binder.IsAssemblyComplete; frame++)
				await YieldOneFrame();
			Assert(binder.IsAssemblyComplete &&
				   binder.GeneratedPartCount == expectedGeneratedParts &&
				   binder.MaxPartsCreatedInCycle <= AegisAssemblyBinder.MaxPartsPerCycle,
				"AEGIS hangar preview refresh did not preserve the incremental loadout assembly.");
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

	private void TestAegisAssemblyRules()
	{
		AegisAssemblyBiasSnapshot noBias = default;
		AegisAssemblyDecision complete = AegisAssemblyRules.Evaluate(
			true, true, true, true, in noBias);
		Assert(complete.HasShapeCatalog &&
			   complete.HasArtPalette &&
			   complete.HasSavedProgress &&
			   complete.HasExplicitCompleteLoadout &&
			   !complete.IsBiasThresholdMet &&
			   complete.SelectedBranch == AegisAssemblyBranch.C &&
			   complete.AppliedRule == AegisAssemblyRule.CompleteLoadoutBaseline,
			"Complete AEGIS resources and loadout did not resolve to the C baseline.");

		AegisAssemblyDecision defaultedLoadout = AegisAssemblyRules.Evaluate(
			true, true, true, false, in noBias);
		Assert(!defaultedLoadout.HasExplicitCompleteLoadout &&
			   defaultedLoadout.SelectedBranch == AegisAssemblyBranch.D &&
			   defaultedLoadout.AppliedRule == AegisAssemblyRule.EffectiveLoadoutFallback,
			"An incomplete explicit loadout did not resolve to the D fallback.");

		AegisAssemblyBiasSnapshot equalBias = new(3, 2, 3, 2, 3, 2);
		AegisAssemblyDecision cTie = AegisAssemblyRules.Evaluate(
			true, true, true, true, in equalBias);
		Assert(cTie.IsBiasThresholdMet &&
			   Mathf.IsEqualApprox((float)cTie.BiasShare, 0.60f) &&
			   cTie.BiasWinner == AegisAssemblyBranch.C &&
			   cTie.SelectedBranch == AegisAssemblyBranch.C,
			"Exactly 60% AEGIS bias or the C-first three-way tie-break failed.");

		AegisAssemblyBiasSnapshot dTieBias = new(2, 3, 3, 2, 3, 2);
		AegisAssemblyDecision dTie = AegisAssemblyRules.Evaluate(
			true, true, true, true, in dTieBias);
		Assert(dTie.BiasWinner == AegisAssemblyBranch.D &&
			   dTie.SelectedBranch == AegisAssemblyBranch.D,
			"The AEGIS D-before-F tie-break failed when C was below threshold.");

		AegisAssemblyBiasSnapshot fBias = new(2, 3, 2, 3, 3, 2);
		AegisAssemblyDecision fWinner = AegisAssemblyRules.Evaluate(
			true, true, true, true, in fBias);
		Assert(fWinner.BiasWinner == AegisAssemblyBranch.F &&
			   fWinner.SelectedBranch == AegisAssemblyBranch.F,
			"The AEGIS F branch was not selected when it alone met the threshold.");

		AegisAssemblyBiasSnapshot belowThreshold = new(5, 4, 5, 4, 5, 4);
		AegisAssemblyDecision noQualifiedBias = AegisAssemblyRules.Evaluate(
			true, true, true, true, in belowThreshold);
		Assert(!noQualifiedBias.IsBiasThresholdMet &&
			   noQualifiedBias.SelectedBranch == AegisAssemblyBranch.C,
			"AEGIS bias below 60% did not preserve the complete-loadout baseline.");

		AegisAssemblyDecision missingCatalog = AegisAssemblyRules.Evaluate(
			false, true, true, true, in noBias);
		AegisAssemblyDecision missingPalette = AegisAssemblyRules.Evaluate(
			true, false, true, true, in noBias);
		AegisAssemblyDecision missingProgress = AegisAssemblyRules.Evaluate(
			true, true, false, true, in noBias);
		Assert(missingCatalog.SelectedBranch == AegisAssemblyBranch.F &&
			   missingCatalog.AppliedRule == AegisAssemblyRule.MissingShapeCatalog &&
			   missingPalette.SelectedBranch == AegisAssemblyBranch.F &&
			   missingPalette.AppliedRule == AegisAssemblyRule.MissingArtPalette &&
			   missingProgress.SelectedBranch == AegisAssemblyBranch.F &&
			   missingProgress.AppliedRule == AegisAssemblyRule.MissingSavedProgress,
			"Missing AEGIS source data did not deterministically select its F safety rules.");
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

		GameSaveData previousCurrent = new() { SchemaVersion = "1.3.0", Alluvion = null! };
		previousCurrent.Checksum = SaveChecksum.Compute(previousCurrent);
		Assert(SaveChecksum.Verify(previousCurrent), "Version 1.3 save checksum did not verify.");
		Assert(SaveSchema.TryMigrate(previousCurrent, out GameSaveData previousCurrentMigrated),
			"Version 1.3 save did not migrate.");
		Assert(previousCurrentMigrated.SchemaVersion == SaveSchema.Current,
			"Version 1.3 save did not reach the current schema.");
		Assert(previousCurrentMigrated.Alluvion is not null &&
			previousCurrentMigrated.Alluvion.Intensity == 0.0f,
			"Version 1.3 save did not receive neutral Alluvion defaults.");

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
			Alluvion = source.Alluvion.Clone(),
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
		destination.Alluvion = source.Alluvion.Clone();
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

	private async Task TestAlluvionSnapshotSanitize()
	{
		AlluvionSnapshot raw = new AlluvionSnapshot(float.NaN, 1.0f, 0.0f, 1.0f);
		AlluvionSnapshot clean = AlluvionSnapshot.Sanitize(in raw);
		Assert(clean.Intensity == 0.0f, "NaN intensity must sanitize to 0.");
		Assert(clean.Decay == 1.0f, "finite decay preserved.");

		raw = new AlluvionSnapshot(5.0f, 1.0f, 0.0f, 1.0f);
		clean = AlluvionSnapshot.Sanitize(in raw);
		Assert(clean.Intensity == 1.0f, "intensity clamped to 1.");
		Assert(clean.DirX == 1.0f && clean.DirY == 0.0f, "direction normalized.");

		raw = new AlluvionSnapshot(0.5f, 1.0f, 0.0f, float.NaN);
		clean = AlluvionSnapshot.Sanitize(in raw);
		Assert(clean.Decay == 0.0f, "NaN decay -> 0.");
		raw = new AlluvionSnapshot(0.5f, 1.0f, 0.0f, -3.0f);
		clean = AlluvionSnapshot.Sanitize(in raw);
		Assert(clean.Decay == 0.0f, "negative decay -> 0.");

		raw = new AlluvionSnapshot(0.5f, float.NaN, 0.0f, 1.0f);
		clean = AlluvionSnapshot.Sanitize(in raw);
		Assert(clean.DirX == 0.0f && clean.DirY == 0.0f, "NaN dir -> (0,0).");
		Assert(clean.Intensity == 0.0f, "NaN dir forces intensity 0.");

		raw = new AlluvionSnapshot(0.5f, 0.0f, 0.0f, 1.0f);
		clean = AlluvionSnapshot.Sanitize(in raw);
		Assert(clean.Intensity == 0.0f, "zero direction with intensity>0 forces intensity 0.");

		raw = new AlluvionSnapshot(0.5f, 3.0f, 4.0f, 1.0f);
		clean = AlluvionSnapshot.Sanitize(in raw);
		Assert(Mathf.IsEqualApprox(clean.DirX, 0.6f) && Mathf.IsEqualApprox(clean.DirY, 0.8f), "direction normalized (3,4).");

		AlluvionDeformationBinder binder = new();
		try
		{
			binder.SetBaseIntensity(0.5f);
			binder.SetDirection(3.0f, 4.0f);
			binder.SetDecay(0.25f);
			binder.PublishSnapshot();
			Assert(Mathf.IsEqualApprox(binder.CurrentSnapshot.Intensity, 0.5f),
				"Binder did not publish its configured intensity.");
			Assert(Mathf.IsEqualApprox(binder.CurrentSnapshot.DirX, 0.6f) &&
				Mathf.IsEqualApprox(binder.CurrentSnapshot.DirY, 0.8f),
				"Binder did not publish a sanitized direction.");
			Assert(Mathf.IsEqualApprox(binder.CurrentSnapshot.Decay, 0.25f),
				"Binder did not publish its configured decay value.");
		}
		finally
		{
			binder.Free();
		}

		await Task.CompletedTask;
	}

	private async Task TestAlluvionSaveData()
	{
		string legacyJson = "{\"playerName\":\"Legacy\"}";
		GameSaveData legacy = JsonSerializer.Deserialize<GameSaveData>(legacyJson, SaveJsonOptions)
			?? throw new InvalidOperationException("legacy deserialize failed.");
		Assert(legacy.Alluvion is not null, "Alluvion must default to nominal when missing in old saves.");
		Assert(legacy.Alluvion!.Intensity == 0.0f, "missing Alluvion state must default to neutral intensity.");
		Assert(legacy.Alluvion.DirX == 0.0f && legacy.Alluvion.DirY == 0.0f, "missing Alluvion direction must be neutral.");

		AlluvionSaveData data = new()
		{
			Intensity = 0.8f,
			DirX = 3.0f,
			DirY = 4.0f,
			Decay = 2.0f
		};
		data.Sanitize();
		Assert(Mathf.IsEqualApprox(data.DirX, 0.6f) && Mathf.IsEqualApprox(data.DirY, 0.8f), "save dir normalized.");

		string json = JsonSerializer.Serialize(data, SaveJsonOptions);
		AlluvionSaveData loaded = JsonSerializer.Deserialize<AlluvionSaveData>(json, SaveJsonOptions)
			?? throw new InvalidOperationException("alluvion deserialize failed.");
		Assert(loaded.Intensity == 0.8f, "round-trip intensity.");

		AlluvionSaveData bad = new()
		{
			Intensity = float.NaN,
			DirX = float.NaN,
			Decay = float.NegativeInfinity
		};
		bad.Sanitize();
		Assert(bad.Intensity == 0.0f, "NaN intensity -> 0.");
		Assert(bad.Decay == 0.0f, "infinite decay -> 0.");
		Assert(bad.DirX == 0.0f && bad.DirY == 0.0f, "NaN dir -> 0.");

		GameSaveData checksummed = new();
		checksummed.Alluvion.Intensity = 0.2f;
		checksummed.Checksum = SaveChecksum.Compute(checksummed);
		Assert(SaveChecksum.Verify(checksummed), "Alluvion checksum did not verify.");
		checksummed.Alluvion.Intensity = 0.3f;
		Assert(!SaveChecksum.Verify(checksummed), "Changing Alluvion data did not invalidate its checksum.");

		await Task.CompletedTask;
	}

	private static void Assert(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException(message);
		}
	}
}
