using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.Core;

public enum ShopPurchaseResult
{
    Purchased,
    InsufficientFunds,
    OutOfStock,
    SaveFailed
}

[GlobalClass]
public partial class LootRewardManager : Node
{
    private const string RewardInventoryPrefix = "reward_loot:";
    private static readonly SemaphoreSlim RewardLock = new(1, 1);
    private static LootRewardManager? _instance;

    public static LootRewardManager Instance =>
        _instance is { } instance && GodotObject.IsInstanceValid(instance)
            ? instance
            : throw new InvalidOperationException("LootRewardManager autoload is unavailable.");

    [Signal]
    public delegate void RewardGrantedEventHandler(string rewardType, int points, string lootId, int lootQuantity);

    public override void _EnterTree()
    {
        if (_instance is not null && _instance != this && GodotObject.IsInstanceValid(_instance))
            throw new InvalidOperationException("Only one LootRewardManager may be active.");

        _instance = this;
    }

    public override void _Ready() =>
        GD.Print("[LootRewardManager] Centralized persistent reward service initialized.");

    public override void _ExitTree()
    {
        if (_instance == this)
            _instance = null;
    }

    public Task<bool> OnCampaignMissionCompleted(string missionId, int basePoints)
    {
        string normalizedId = ValidateRewardId(missionId, nameof(missionId));
        int reward = CalculateReward(basePoints, 2, "campaign mission");
        GD.Print($"[LootRewardManager] Campaign mission '{normalizedId}' completed: +{reward} points.");
        return DepositRewardAsync("campaign", reward, "campaign_supply_cache", 1);
    }

    public Task<bool> OnBossDefeated(string bossId, int basePoints)
    {
        string normalizedId = ValidateRewardId(bossId, nameof(bossId));
        int reward = CalculateReward(basePoints, 5, "boss");
        string lootId = $"boss_core:{normalizedId}";
        GD.Print($"[LootRewardManager] Boss '{normalizedId}' defeated: +{reward} points and {lootId}.");
        return DepositRewardAsync("boss", reward, lootId, 1);
    }

    public Task<bool> OnDuelCompleted(bool won, int basePoints)
    {
        int reward = CalculateReward(basePoints, won ? 3 : 1, "duel");
        string lootId = won ? "duel_victory_cache" : "duel_participation_cache";
        GD.Print($"[LootRewardManager] Duel {(won ? "won" : "lost")}: +{reward} points and {lootId}.");
        return DepositRewardAsync("duel", reward, lootId, 1);
    }

    public Task<bool> OnHordeWaveCompleted(int waveNumber, int basePoints)
    {
        if (waveNumber <= 0)
            throw new ArgumentOutOfRangeException(nameof(waveNumber));
        if (basePoints < 0)
            throw new ArgumentOutOfRangeException(nameof(basePoints));

        long multiplier = 1L + waveNumber / 10;
        int reward = CalculateReward(basePoints, multiplier, "horde wave");
        GD.Print($"[LootRewardManager] Horde wave {waveNumber} completed: +{reward} points.");
        return DepositRewardAsync("horde", reward, "horde_supply_cache", 1);
    }

    public async Task<bool> DepositPointsAsync(int points)
    {
        if (points < 0)
            throw new ArgumentOutOfRangeException(nameof(points));
        if (points == 0)
            return true;

        return await DepositRewardAsync("horde_bank", points, lootId: null, lootQuantity: 0);
    }

    public async Task<bool> SpendPointsAsync(int points)
    {
        if (points <= 0)
            throw new ArgumentOutOfRangeException(nameof(points));

        await RewardLock.WaitAsync();
        try
        {
            SaveManager saveManager = GetSaveManager();
            int previousPoints = saveManager.CurrentData.TotalCurrency;
            if (previousPoints < points)
            {
                GD.Print($"[LootRewardManager] Purchase unavailable: requested {points}, available {previousPoints}.");
                return false;
            }

            saveManager.CurrentData.TotalCurrency = previousPoints - points;
            if (!await saveManager.SaveGameAsync())
            {
                saveManager.CurrentData.TotalCurrency = previousPoints;
                GD.PushError("[LootRewardManager] Could not persist currency spend; purchase was not completed.");
                return false;
            }

            GD.Print(
                $"[LootRewardManager] Persisted currency spend: -{points} points; " +
                $"total {saveManager.CurrentData.TotalCurrency}.");
            return true;
        }
        finally
        {
            RewardLock.Release();
        }
    }

    public async Task<ShopPurchaseResult> TryPurchaseShopItemAsync(
        string itemId,
        int pointCost,
        int stockLimit,
        int saveSlot = 1,
        IReadOnlyCollection<string>? sharedStockItemIds = null,
        int sharedStockLimit = 0)
    {
        if (string.IsNullOrWhiteSpace(itemId) || itemId.Length > 128 ||
            pointCost <= 0 || stockLimit <= 0 || saveSlot <= 0 ||
            (sharedStockItemIds is null && sharedStockLimit != 0) ||
            (sharedStockItemIds is not null && sharedStockLimit <= 0))
        {
            throw new ArgumentException("Shop purchase details are invalid.");
        }

        if (sharedStockItemIds is not null)
        {
            bool includesPurchasedItem = false;
            foreach (string sharedItemId in sharedStockItemIds)
            {
                if (string.IsNullOrWhiteSpace(sharedItemId) || sharedItemId.Length > 128)
                    throw new ArgumentException("Shared stock item IDs are invalid.");
                includesPurchasedItem |= string.Equals(
                    sharedItemId,
                    itemId,
                    StringComparison.Ordinal);
            }

            if (!includesPurchasedItem)
                throw new ArgumentException("Shared stock must include the purchased item.");
        }

        await RewardLock.WaitAsync();
        try
        {
            SaveManager saveManager = GetSaveManager();
            Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
            string inventoryKey = $"shop_item:{itemId}";
            inventory.TryGetValue(inventoryKey, out int ownedCount);
            if (ownedCount < 0)
                throw new InvalidOperationException($"Shop inventory count for '{itemId}' is invalid.");
            if (ownedCount >= stockLimit)
                return ShopPurchaseResult.OutOfStock;

            if (sharedStockItemIds is not null)
            {
                int sharedOwnedCount = 0;
                foreach (string sharedItemId in sharedStockItemIds)
                {
                    inventory.TryGetValue($"shop_item:{sharedItemId}", out int itemCount);
                    if (itemCount < 0)
                        throw new InvalidOperationException(
                            $"Shop inventory count for '{sharedItemId}' is invalid.");
                    sharedOwnedCount = checked(sharedOwnedCount + itemCount);
                }

                if (sharedOwnedCount >= sharedStockLimit)
                    return ShopPurchaseResult.OutOfStock;
            }

            int previousPoints = saveManager.CurrentData.TotalCurrency;
            if (previousPoints < pointCost)
                return ShopPurchaseResult.InsufficientFunds;

            saveManager.CurrentData.TotalCurrency = previousPoints - pointCost;
            inventory[inventoryKey] = ownedCount + 1;
            if (await saveManager.SaveGameAsync(saveSlot))
            {
                GD.Print($"[LootRewardManager] Purchased shop item '{itemId}' for {pointCost} points.");
                return ShopPurchaseResult.Purchased;
            }

            saveManager.CurrentData.TotalCurrency = previousPoints;
            if (ownedCount == 0)
                inventory.Remove(inventoryKey);
            else
                inventory[inventoryKey] = ownedCount;
            GD.PushError($"[LootRewardManager] Shop purchase '{itemId}' failed to save; purchase was rolled back.");
            return ShopPurchaseResult.SaveFailed;
        }
        finally
        {
            RewardLock.Release();
        }
    }

    public async Task<bool> TryConsumeShopItemAsync(string itemId, int saveSlot = 1)
    {
        if (string.IsNullOrWhiteSpace(itemId) || itemId.Length > 128 || saveSlot <= 0)
            throw new ArgumentException("Shop item consumption details are invalid.");

        await RewardLock.WaitAsync();
        try
        {
            SaveManager saveManager = GetSaveManager();
            Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
            string inventoryKey = $"shop_item:{itemId}";
            inventory.TryGetValue(inventoryKey, out int ownedCount);
            if (ownedCount < 0)
                throw new InvalidOperationException($"Shop inventory count for '{itemId}' is invalid.");
            if (ownedCount == 0)
                return false;

            if (ownedCount == 1)
                inventory.Remove(inventoryKey);
            else
                inventory[inventoryKey] = ownedCount - 1;

            if (await saveManager.SaveGameAsync(saveSlot))
                return true;

            inventory[inventoryKey] = ownedCount;
            GD.PushError($"[LootRewardManager] Could not persist consumption of '{itemId}'; item restored.");
            return false;
        }
        finally
        {
            RewardLock.Release();
        }
    }

    public int GetCurrentPoints() => GetSaveManager().CurrentData.TotalCurrency;

    public async Task<bool> GrantExperienceAsync(int amount)
    {
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        if (amount == 0)
            return true;

        await RewardLock.WaitAsync();
        try
        {
            SaveManager saveManager = GetSaveManager();
            PlayerProgressionManager progression = PlayerProgressionManager.Instance;
            PlayerProgressionManager.XpMutation mutation =
                progression.ApplyRewardExperience(saveManager.CurrentData, amount);
            if (!await saveManager.SaveGameAsync())
            {
                progression.RollbackRewardExperience(saveManager.CurrentData, mutation);
                GD.PushError("[LootRewardManager] Could not persist progression XP; XP remains ungranted.");
                return false;
            }

            progression.NotifyRewardExperienceSaved(mutation);
            return true;
        }
        finally
        {
            RewardLock.Release();
        }
    }

    public async Task<bool> GrantBountyExperienceAsync(int amount, string rewardClaimKey)
    {
        if (amount < 0 || string.IsNullOrWhiteSpace(rewardClaimKey))
            throw new ArgumentOutOfRangeException(nameof(amount));

        await RewardLock.WaitAsync();
        try
        {
            SaveManager saveManager = GetSaveManager();
            Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
            if (inventory.TryGetValue(rewardClaimKey, out int claimed) && claimed == 1)
                return true;

            PlayerProgressionManager progression = PlayerProgressionManager.Instance;
            PlayerProgressionManager.XpMutation mutation =
                progression.ApplyRewardExperience(saveManager.CurrentData, amount);
            inventory[rewardClaimKey] = 1;
            if (!await saveManager.SaveGameAsync())
            {
                progression.RollbackRewardExperience(saveManager.CurrentData, mutation);
                inventory.Remove(rewardClaimKey);
                GD.PushError($"[LootRewardManager] Could not persist bounty reward '{rewardClaimKey}'.");
                return false;
            }

            progression.NotifyRewardExperienceSaved(mutation);
            return true;
        }
        finally
        {
            RewardLock.Release();
        }
    }

    public async Task<bool> SetInventoryValueAsync(string key, int value)
    {
        if (string.IsNullOrWhiteSpace(key) || value < 0)
            throw new ArgumentOutOfRangeException(nameof(value));

        await RewardLock.WaitAsync();
        try
        {
            SaveManager saveManager = GetSaveManager();
            Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
            bool existed = inventory.TryGetValue(key, out int previous);
            inventory[key] = value;
            if (await saveManager.SaveGameAsync())
                return true;

            if (existed)
                inventory[key] = previous;
            else
                inventory.Remove(key);
            GD.PushError($"[LootRewardManager] Could not persist inventory value '{key}'.");
            return false;
        }
        finally
        {
            RewardLock.Release();
        }
    }

    public async Task<bool> TryCraftUpgradeAsync(
        string recipeId,
        int pointCost,
        string materialKey,
        int materialAmount,
        int maximumRank)
    {
        if (string.IsNullOrWhiteSpace(recipeId) || string.IsNullOrWhiteSpace(materialKey) ||
            pointCost <= 0 || materialAmount <= 0 || maximumRank <= 0)
        {
            throw new ArgumentException("Crafting recipe values are invalid.");
        }

        await RewardLock.WaitAsync();
        try
        {
            SaveManager saveManager = GetSaveManager();
            Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
            int previousPoints = saveManager.CurrentData.TotalCurrency;
            inventory.TryGetValue(materialKey, out int previousMaterial);
            string upgradeKey = $"craft:{recipeId}";
            inventory.TryGetValue(upgradeKey, out int previousRank);
            if (previousPoints < pointCost || previousMaterial < materialAmount ||
                previousRank >= maximumRank)
            {
                GD.Print($"[LootRewardManager] Craft unavailable: {recipeId}.");
                return false;
            }

            saveManager.CurrentData.TotalCurrency = previousPoints - pointCost;
            inventory[materialKey] = previousMaterial - materialAmount;
            inventory[upgradeKey] = previousRank + 1;
            if (await saveManager.SaveGameAsync())
            {
                GD.Print($"[LootRewardManager] Crafted {recipeId} rank {previousRank + 1}/{maximumRank}.");
                return true;
            }

            saveManager.CurrentData.TotalCurrency = previousPoints;
            inventory[materialKey] = previousMaterial;
            inventory[upgradeKey] = previousRank;
            GD.PushError($"[LootRewardManager] Craft '{recipeId}' failed to save; resources restored.");
            return false;
        }
        finally
        {
            RewardLock.Release();
        }
    }

    public Task<bool> AddMaterialAsync(string materialId, int amount)
    {
        if (string.IsNullOrWhiteSpace(materialId) || amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        return AddInventoryAmountAsync($"material:{materialId}", amount);
    }

    private async Task<bool> AddInventoryAmountAsync(string key, int amount)
    {
        await RewardLock.WaitAsync();
        try
        {
            SaveManager saveManager = GetSaveManager();
            Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
            inventory.TryGetValue(key, out int previous);
            long next = (long)previous + amount;
            if (previous < 0 || next > int.MaxValue)
            {
                GD.PushError($"[LootRewardManager] Material award for '{key}' would overflow.");
                return false;
            }

            inventory[key] = (int)next;
            if (await saveManager.SaveGameAsync())
                return true;

            if (previous == 0)
                inventory.Remove(key);
            else
                inventory[key] = previous;
            GD.PushError($"[LootRewardManager] Could not persist material award '{key}'.");
            return false;
        }
        finally
        {
            RewardLock.Release();
        }
    }

    private async Task<bool> DepositRewardAsync(
        string rewardType,
        int points,
        string? lootId,
        int lootQuantity)
    {
        if (points < 0)
            throw new ArgumentOutOfRangeException(nameof(points));
        if ((lootId is null && lootQuantity != 0) ||
            (lootId is not null && (string.IsNullOrWhiteSpace(lootId) || lootQuantity <= 0)))
        {
            throw new ArgumentException("Loot ID and quantity must be provided together.");
        }

        await RewardLock.WaitAsync();
        try
        {
            SaveManager saveManager = GetSaveManager();
            PlayerProgressionManager? progression = points > 0
                ? PlayerProgressionManager.Instance
                : null;
            PlayerProgressionManager.XpMutation? xpMutation = progression is not null
                ? progression.ApplyRewardExperience(saveManager.CurrentData, points / 2)
                : null;
            int previousPoints = saveManager.CurrentData.TotalCurrency;
            long nextPoints = (long)previousPoints + points;
            if (nextPoints > int.MaxValue)
            {
                if (xpMutation is not null && progression is not null)
                    progression.RollbackRewardExperience(saveManager.CurrentData, xpMutation);
                GD.PushError("[LootRewardManager] Reward rejected: persistent currency would overflow.");
                return false;
            }

            int previousLootQuantity = 0;
            string? inventoryKey = null;
            if (lootId is not null)
            {
                inventoryKey = $"{RewardInventoryPrefix}{lootId}";
                saveManager.CurrentData.PowerUpsInventory.TryGetValue(inventoryKey, out previousLootQuantity);
                long nextLootQuantity = (long)previousLootQuantity + lootQuantity;
                if (previousLootQuantity < 0 || nextLootQuantity > int.MaxValue)
                {
                    if (xpMutation is not null && progression is not null)
                        progression.RollbackRewardExperience(saveManager.CurrentData, xpMutation);
                    GD.PushError($"[LootRewardManager] Reward rejected: inventory count for '{lootId}' would overflow.");
                    return false;
                }
            }

            saveManager.CurrentData.TotalCurrency = (int)nextPoints;
            if (inventoryKey is not null)
                saveManager.CurrentData.PowerUpsInventory[inventoryKey] = previousLootQuantity + lootQuantity;

            if (!await saveManager.SaveGameAsync())
            {
                saveManager.CurrentData.TotalCurrency = previousPoints;
                if (xpMutation is not null && progression is not null)
                    progression.RollbackRewardExperience(saveManager.CurrentData, xpMutation);
                if (inventoryKey is not null)
                {
                    if (previousLootQuantity == 0)
                        saveManager.CurrentData.PowerUpsInventory.Remove(inventoryKey);
                    else
                        saveManager.CurrentData.PowerUpsInventory[inventoryKey] = previousLootQuantity;
                }

                GD.PushError($"[LootRewardManager] Could not persist {rewardType} reward; reward remains ungranted.");
                return false;
            }

            EmitSignal(SignalName.RewardGranted, rewardType, points, lootId ?? string.Empty, lootQuantity);
            if (xpMutation is not null && progression is not null)
                progression.NotifyRewardExperienceSaved(xpMutation);
            GD.Print(
                $"[LootRewardManager] Persisted {rewardType} reward: +{points} points; " +
                $"total {saveManager.CurrentData.TotalCurrency}.");
            return true;
        }
        finally
        {
            RewardLock.Release();
        }
    }

    private SaveManager GetSaveManager() =>
        GetTree().Root.GetNodeOrNull<SaveManager>("SaveManager")
        ?? throw new InvalidOperationException("SaveManager autoload is unavailable.");

    private static int CalculateReward(int basePoints, long multiplier, string rewardType)
    {
        if (basePoints < 0)
            throw new ArgumentOutOfRangeException(nameof(basePoints));
        if (multiplier <= 0)
            throw new ArgumentOutOfRangeException(nameof(multiplier));

        long reward = (long)basePoints * multiplier;
        if (reward > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(basePoints), $"{rewardType} reward exceeds supported currency.");
        return (int)reward;
    }

    private static string ValidateRewardId(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("Reward identifier cannot be empty.", parameterName);

        return value.Trim();
    }
}
