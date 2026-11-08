using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.Core;

[GlobalClass]
public partial class PlayerProgressionManager : Node
{
    private const string LevelKey = "progression:level";
    private const string ExperienceKey = "progression:xp";
    private const string AegisCoreTokenKey = "progression:aegis_core_tokens";
    private const int BaseExperienceRequirement = 1_000;

    private SaveManager? _saveManager;
    private static PlayerProgressionManager? _instance;

    public static PlayerProgressionManager Instance =>
        _instance is { } instance && GodotObject.IsInstanceValid(instance)
            ? instance
            : throw new InvalidOperationException("PlayerProgressionManager autoload is unavailable.");

    public int CurrentLevel { get; private set; } = 1;
    public int CurrentXP { get; private set; }
    public int XPToNextLevel { get; private set; } = BaseExperienceRequirement;
    public int AegisCoreTokens { get; private set; }

    [Signal]
    public delegate void LevelUpEventHandler(int newLevel);

    [Signal]
    public delegate void XPChangedEventHandler(int currentXP, int maxXP);

    [Signal]
    public delegate void AegisCoreTokenUnlockedEventHandler(int totalTokens);

    internal readonly record struct StoredInventoryValue(bool Exists, int Value);

    internal sealed class XpMutation
    {
        internal StoredInventoryValue PreviousLevel { get; init; }
        internal StoredInventoryValue PreviousXp { get; init; }
        internal StoredInventoryValue PreviousCoreTokens { get; init; }
        internal int NewLevel { get; init; }
        internal int NewXp { get; init; }
        internal int NewCoreTokens { get; init; }
        internal int[] LevelsReached { get; init; } = Array.Empty<int>();
    }

    public override void _EnterTree()
    {
        if (_instance is not null && _instance != this && GodotObject.IsInstanceValid(_instance))
            throw new InvalidOperationException("Only one PlayerProgressionManager may be active.");

        _instance = this;
    }

    public override void _Ready()
    {
        _saveManager = GetNodeOrNull<SaveManager>("/root/SaveManager")
            ?? throw new InvalidOperationException("Player progression requires the SaveManager autoload.");
        _saveManager.GameLoaded += OnGameLoaded;
        RefreshFromSave();
    }

    public override void _ExitTree()
    {
        if (_saveManager is not null && GodotObject.IsInstanceValid(_saveManager))
            _saveManager.GameLoaded -= OnGameLoaded;
        if (_instance == this)
            _instance = null;
    }

    public Task<bool> AddXPAsync(int amount)
    {
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount), "Experience must be non-negative.");

        return LootRewardManager.Instance.GrantExperienceAsync(amount);
    }

    internal XpMutation ApplyRewardExperience(GameSaveData data, int amount)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        if (data.PowerUpsInventory is null)
            throw new InvalidOperationException("Save inventory is unavailable for progression data.");

        Dictionary<string, int> inventory = data.PowerUpsInventory;
        StoredInventoryValue previousLevel = ReadStoredValue(inventory, LevelKey, 1);
        StoredInventoryValue previousXp = ReadStoredValue(inventory, ExperienceKey, 0);
        StoredInventoryValue previousTokens = ReadStoredValue(inventory, AegisCoreTokenKey, 0);
        int level = previousLevel.Value;
        long experience = (long)previousXp.Value + amount;
        int tokens = previousTokens.Value;
        var levelsReached = new List<int>();

        while (level < int.MaxValue && experience >= GetXpRequiredForLevel(level))
        {
            experience -= GetXpRequiredForLevel(level);
            level++;
            levelsReached.Add(level);
            if (level % 5 == 0)
                tokens = checked(tokens + 1);
        }

        if (experience > int.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(amount), "Experience total exceeds supported storage.");

        inventory[LevelKey] = level;
        inventory[ExperienceKey] = (int)experience;
        inventory[AegisCoreTokenKey] = tokens;

        return new XpMutation
        {
            PreviousLevel = previousLevel,
            PreviousXp = previousXp,
            PreviousCoreTokens = previousTokens,
            NewLevel = level,
            NewXp = (int)experience,
            NewCoreTokens = tokens,
            LevelsReached = levelsReached.ToArray()
        };
    }

    internal void RollbackRewardExperience(GameSaveData data, XpMutation mutation)
    {
        RestoreStoredValue(data.PowerUpsInventory, LevelKey, mutation.PreviousLevel);
        RestoreStoredValue(data.PowerUpsInventory, ExperienceKey, mutation.PreviousXp);
        RestoreStoredValue(data.PowerUpsInventory, AegisCoreTokenKey, mutation.PreviousCoreTokens);
    }

    internal void NotifyRewardExperienceSaved(XpMutation mutation)
    {
        CurrentLevel = mutation.NewLevel;
        CurrentXP = mutation.NewXp;
        XPToNextLevel = GetXpRequiredForLevel(CurrentLevel);
        AegisCoreTokens = mutation.NewCoreTokens;
        EmitSignal(SignalName.XPChanged, CurrentXP, XPToNextLevel);

        foreach (int level in mutation.LevelsReached)
        {
            GD.Print($"[Progression] Nivel {level}. XP: {CurrentXP}/{XPToNextLevel}.");
            EmitSignal(SignalName.LevelUp, level);
            if (level % 5 == 0)
            {
                GD.Print($"[Progression] Núcleo AEGIS desbloqueado. Tokens: {AegisCoreTokens}.");
                EmitSignal(SignalName.AegisCoreTokenUnlocked, AegisCoreTokens);
            }
        }

        GD.Print($"[Progression] Estado guardado: nivel {CurrentLevel}, XP {CurrentXP}/{XPToNextLevel}.");
    }

    public static int GetXpRequiredForLevel(int level)
    {
        if (level <= 0)
            throw new ArgumentOutOfRangeException(nameof(level));

        return (int)Math.Min(int.MaxValue, (long)BaseExperienceRequirement * level);
    }

    private void OnGameLoaded(int slot) => RefreshFromSave();

    private void RefreshFromSave()
    {
        if (_saveManager is null)
            return;

        Dictionary<string, int> inventory = _saveManager.CurrentData.PowerUpsInventory;
        CurrentLevel = ReadStoredValue(inventory, LevelKey, 1).Value;
        CurrentXP = ReadStoredValue(inventory, ExperienceKey, 0).Value;
        AegisCoreTokens = ReadStoredValue(inventory, AegisCoreTokenKey, 0).Value;
        XPToNextLevel = GetXpRequiredForLevel(CurrentLevel);
        GD.Print(
            $"[Progression] Jugador en nivel {CurrentLevel}. " +
            $"XP: {CurrentXP}/{XPToNextLevel}; núcleos AEGIS: {AegisCoreTokens}.");
        EmitSignal(SignalName.XPChanged, CurrentXP, XPToNextLevel);
    }

    private static StoredInventoryValue ReadStoredValue(
        Dictionary<string, int> inventory,
        string key,
        int defaultValue)
    {
        if (!inventory.TryGetValue(key, out int value))
            return new StoredInventoryValue(false, defaultValue);
        if (value < 0)
            throw new InvalidOperationException($"Saved progression value '{key}' cannot be negative.");

        return new StoredInventoryValue(true, value);
    }

    private static void RestoreStoredValue(
        Dictionary<string, int> inventory,
        string key,
        StoredInventoryValue storedValue)
    {
        if (storedValue.Exists)
            inventory[key] = storedValue.Value;
        else
            inventory.Remove(key);
    }
}
