using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.Core;

[GlobalClass]
public partial class BountyManager : Node
{
    private const string Prefix = "bounty:";
    private const string DayKey = Prefix + "day";
    private const string AcceptedPrefix = Prefix + "accepted:";
    private const string ProgressPrefix = Prefix + "progress:";
    private const string CompletedPrefix = Prefix + "completed:";
    private const string RewardPrefix = Prefix + "rewarded:";
    private readonly SemaphoreSlim _progressGate = new(1, 1);
    private readonly List<BountyDefinition> _dailyBounties = new(3);
    private readonly Dictionary<string, int> _pendingProgress = new(6);
    private readonly Dictionary<string, int> _pendingWaveProgress = new(3);
    private SaveManager? _saveManager;
    private Window? _rootWindow;
    private bool _closeRequestInProgress;
    private static BountyManager? _instance;

    private static readonly BountyDefinition[] BountyPool =
    {
        new("eliminate_50", "ELIMINATE 50 HOSTILES", BountyObjective.Kills, 50, 500),
        new("parry_20", "EXECUTE 20 PARRIES", BountyObjective.Parries, 20, 750),
        new("reach_wave_10", "REACH HORDE WAVE 10", BountyObjective.Wave, 10, 1_000),
        new("eliminate_100", "ELIMINATE 100 HOSTILES", BountyObjective.Kills, 100, 1_000),
        new("parry_50", "EXECUTE 50 PARRIES", BountyObjective.Parries, 50, 1_500),
        new("reach_wave_15", "REACH HORDE WAVE 15", BountyObjective.Wave, 15, 1_500)
    };

    public static BountyManager Instance =>
        _instance is { } instance && GodotObject.IsInstanceValid(instance)
            ? instance
            : throw new InvalidOperationException("BountyManager autoload is unavailable.");

    public IReadOnlyList<BountyDefinition> DailyBounties => _dailyBounties;

    public readonly record struct BountyDefinition(
        string Id,
        string Description,
        BountyObjective Objective,
        int TargetAmount,
        int RewardXP);

    public enum BountyObjective
    {
        Kills,
        Parries,
        Wave
    }

    [Signal]
    public delegate void BountyChangedEventHandler(string bountyId, int progress, bool accepted, bool completed);

    public override void _EnterTree()
    {
        if (_instance is not null && _instance != this && GodotObject.IsInstanceValid(_instance))
            throw new InvalidOperationException("Only one BountyManager may be active.");
        _instance = this;
    }

    public override async void _Ready()
    {
        _saveManager = GetNodeOrNull<SaveManager>("/root/SaveManager")
            ?? throw new InvalidOperationException("BountyManager requires SaveManager.");
        _rootWindow = GetTree().Root;
        _rootWindow.CloseRequested += OnWindowCloseRequested;
        await EnsureDailyBountiesAsync();
        await ClaimPendingRewardsAsync();
        EmitCurrentState();
    }

    public override void _Notification(int what)
    {
        if (what == (int)NotificationApplicationPaused ||
            what == (int)NotificationApplicationFocusOut)
            FlushOnLifecycleAsync();
    }

    public override void _ExitTree()
    {
        if (_rootWindow is not null && GodotObject.IsInstanceValid(_rootWindow))
            _rootWindow.CloseRequested -= OnWindowCloseRequested;
        _rootWindow = null;
        if (_instance == this)
            _instance = null;
    }

    private async void OnWindowCloseRequested()
    {
        if (_closeRequestInProgress)
            return;

        _closeRequestInProgress = true;
        try
        {
            if (await FlushPendingProgressAsync())
            {
                GetTree().Quit();
                return;
            }
        }
        finally
        {
            _closeRequestInProgress = false;
        }

        GD.PushError(
            "[BountyManager] Window close was cancelled because pending bounty progress could not be saved.");
    }

    private async void FlushOnLifecycleAsync()
    {
        await FlushPendingProgressAsync();
    }

    public async Task<bool> AcceptBountyAsync(string bountyId)
    {
        BountyDefinition definition = GetDefinition(bountyId);
        if (GetValue(AcceptedPrefix + definition.Id) == 1)
            return true;

        bool saved = await LootRewardManager.Instance.SetInventoryValueAsync(
            AcceptedPrefix + definition.Id,
            1);
        if (saved)
            EmitBountyState(definition);
        return saved;
    }

    public Task RecordKillAsync() => RecordProgressAsync(BountyObjective.Kills, 1);
    public Task RecordParryAsync() => RecordProgressAsync(BountyObjective.Parries, 1);
    public Task RecordWaveReachedAsync(int wave) =>
        RecordProgressAsync(BountyObjective.Wave, wave);

    public (int Progress, bool Accepted, bool Completed) GetState(string bountyId)
    {
        BountyDefinition definition = GetDefinition(bountyId);
        string id = definition.Id;
        return (
            Math.Min(definition.TargetAmount, GetValue(ProgressPrefix + id)),
            GetValue(AcceptedPrefix + id) == 1,
            GetValue(CompletedPrefix + id) == 1);
    }

    private async Task RecordProgressAsync(BountyObjective objective, int amount)
    {
        if (amount <= 0)
            return;

        await _progressGate.WaitAsync();
        try
        {
            await ApplyProgressAsync(objective, amount);
        }
        finally
        {
            _progressGate.Release();
        }
    }

    private async Task ApplyProgressAsync(BountyObjective objective, int amount)
    {
        foreach (BountyDefinition definition in _dailyBounties)
        {
            if (definition.Objective != objective || GetValue(AcceptedPrefix + definition.Id) != 1 ||
                GetValue(CompletedPrefix + definition.Id) == 1)
            {
                continue;
            }

            string progressKey = ProgressPrefix + definition.Id;
            if (objective == BountyObjective.Wave)
                _pendingWaveProgress[progressKey] =
                    Math.Max(_pendingWaveProgress.TryGetValue(progressKey, out int waveValue) ? waveValue : 0, amount);
            else
                _pendingProgress[progressKey] =
                    (_pendingProgress.TryGetValue(progressKey, out int pendingValue) ? pendingValue : 0) + amount;
        }
    }

    public async Task<bool> FlushPendingProgressAsync()
    {
        await _progressGate.WaitAsync();
        try
        {
            if (_pendingProgress.Count == 0 && _pendingWaveProgress.Count == 0)
                return true;

            SaveManager saveManager = _saveManager
                ?? throw new InvalidOperationException("Bounty save data is unavailable.");
            Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
            var previousValues = new Dictionary<string, int>(_pendingProgress.Count + _pendingWaveProgress.Count);
            var changedDefinitions = new List<BountyDefinition>(_dailyBounties.Count);

            foreach (KeyValuePair<string, int> pending in _pendingProgress)
            {
                BountyDefinition? definition = FindAcceptedDefinitionForProgressKey(pending.Key);
                if (definition is null)
                    continue;
                BountyDefinition current = definition.Value;
                int previous = GetValue(pending.Key);
                int next = (int)Math.Min(current.TargetAmount, (long)previous + pending.Value);
                previousValues[pending.Key] = previous;
                inventory[pending.Key] = next;
                changedDefinitions.Add(current);
                if (next >= current.TargetAmount)
                    inventory[CompletedPrefix + current.Id] = 1;
            }

            foreach (KeyValuePair<string, int> pending in _pendingWaveProgress)
            {
                BountyDefinition? definition = FindAcceptedDefinitionForProgressKey(pending.Key);
                if (definition is null)
                    continue;
                BountyDefinition current = definition.Value;
                int previous = GetValue(pending.Key);
                int next = Math.Max(previous, pending.Value);
                previousValues[pending.Key] = previous;
                inventory[pending.Key] = next;
                changedDefinitions.Add(current);
                if (next >= current.TargetAmount)
                    inventory[CompletedPrefix + current.Id] = 1;
            }

            if (!await saveManager.SaveGameAsync())
            {
                foreach (KeyValuePair<string, int> previous in previousValues)
                    inventory[previous.Key] = previous.Value;
                foreach (BountyDefinition definition in changedDefinitions)
                    inventory.Remove(CompletedPrefix + definition.Id);
                GD.PushError("[BountyManager] Could not save pending bounty progress.");
                return false;
            }

            _pendingProgress.Clear();
            _pendingWaveProgress.Clear();
            foreach (BountyDefinition definition in changedDefinitions)
            {
                int next = GetValue(ProgressPrefix + definition.Id);
                bool completed = next >= definition.TargetAmount;
                EmitSignal(SignalName.BountyChanged, definition.Id, next, true, completed);
                if (completed)
                    await ClaimRewardAsync(definition);
            }
            return true;
        }
        finally
        {
            _progressGate.Release();
        }
    }

    private BountyDefinition? FindAcceptedDefinitionForProgressKey(string progressKey)
    {
        foreach (BountyDefinition definition in _dailyBounties)
        {
            if (progressKey == ProgressPrefix + definition.Id &&
                GetValue(AcceptedPrefix + definition.Id) == 1 &&
                GetValue(CompletedPrefix + definition.Id) == 0)
                return definition;
        }
        return null;
    }

    private async Task EnsureDailyBountiesAsync()
    {
        SaveManager saveManager = _saveManager
            ?? throw new InvalidOperationException("BountyManager is not ready.");
        string today = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        Dictionary<string, int> inventory = saveManager.CurrentData.PowerUpsInventory;
        int dayCode = GetDayCode(today);
        _dailyBounties.Clear();
        var randomizedPool = new List<BountyDefinition>(BountyPool);
        var random = new Random(dayCode);
        for (int index = randomizedPool.Count - 1; index > 0; index--)
        {
            int swapIndex = random.Next(index + 1);
            (randomizedPool[index], randomizedPool[swapIndex]) =
                (randomizedPool[swapIndex], randomizedPool[index]);
        }

        _dailyBounties.AddRange(randomizedPool.GetRange(0, 3));
        if (inventory.TryGetValue(DayKey, out int encodedDay) &&
            encodedDay == dayCode)
        {
            return;
        }

        foreach (string key in new List<string>(inventory.Keys))
        {
            if (key.StartsWith(Prefix, StringComparison.Ordinal))
                inventory.Remove(key);
        }

        inventory[DayKey] = dayCode;
        if (!await saveManager.SaveGameAsync())
            GD.PushError("[BountyManager] Could not persist the daily contract rotation.");
        GD.Print($"[BountyManager] Daily contracts refreshed for {today}.");
    }

    private async Task ClaimPendingRewardsAsync()
    {
        foreach (BountyDefinition definition in _dailyBounties)
        {
            if (GetValue(CompletedPrefix + definition.Id) == 1 &&
                GetValue(RewardPrefix + definition.Id) == 0)
            {
                await ClaimRewardAsync(definition);
            }
        }
    }

    private async Task ClaimRewardAsync(BountyDefinition definition)
    {
        bool granted = await LootRewardManager.Instance.GrantBountyExperienceAsync(
            definition.RewardXP,
            RewardPrefix + definition.Id);
        if (!granted)
            GD.PushError($"[BountyManager] Reward for '{definition.Id}' remains pending.");
        else
            GD.Print($"[BountyManager] Contract complete: {definition.Description}; +{definition.RewardXP} XP.");
    }

    private int GetValue(string key)
    {
        Dictionary<string, int> inventory = _saveManager?.CurrentData.PowerUpsInventory
            ?? throw new InvalidOperationException("Bounty save data is unavailable.");
        if (!inventory.TryGetValue(key, out int value))
            return 0;
        if (value < 0)
            throw new InvalidOperationException($"Saved bounty value '{key}' cannot be negative.");
        return value;
    }

    private void EmitCurrentState()
    {
        foreach (BountyDefinition definition in _dailyBounties)
            EmitBountyState(definition);
    }

    private void EmitBountyState(BountyDefinition definition)
    {
        (int progress, bool accepted, bool completed) = GetState(definition.Id);
        EmitSignal(SignalName.BountyChanged, definition.Id, progress, accepted, completed);
    }

    private BountyDefinition GetDefinition(string bountyId) =>
        _dailyBounties.Find(definition =>
            string.Equals(definition.Id, bountyId, StringComparison.Ordinal))
        is BountyDefinition match && !string.IsNullOrEmpty(match.Id)
            ? match
            : throw new ArgumentException($"Unknown daily bounty '{bountyId}'.", nameof(bountyId));

    private static int GetDayCode(string date) =>
        int.Parse(date.Replace("-", string.Empty, StringComparison.Ordinal),
            System.Globalization.CultureInfo.InvariantCulture);
}
