using System;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.Core;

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
            PlayerProgressionManager.XpMutation? xpMutation = points > 0
                ? progression!.ApplyRewardExperience(saveManager.CurrentData, points / 2)
                : null;
            int previousPoints = saveManager.CurrentData.TotalCurrency;
            long nextPoints = (long)previousPoints + points;
            if (nextPoints > int.MaxValue)
            {
                if (xpMutation is not null)
                    progression!.RollbackRewardExperience(saveManager.CurrentData, xpMutation);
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
                    if (xpMutation is not null)
                        progression!.RollbackRewardExperience(saveManager.CurrentData, xpMutation);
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
                if (xpMutation is not null)
                    progression!.RollbackRewardExperience(saveManager.CurrentData, xpMutation);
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
            if (xpMutation is not null)
                progression!.NotifyRewardExperienceSaved(xpMutation);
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
