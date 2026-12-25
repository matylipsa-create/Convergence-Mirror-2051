using System;
using System.Text.Json;
using Godot;
using Convergence.Combat;
using Convergence.Modes.Horde;
using Convergence.Systems;
using Convergence.Progression;
using Sinerys.Core.Persistence;

namespace ConquerOfDarkness.Core;

public enum ItemRarity
{
    Common,
    Uncommon,
    Rare,
    Epic,
    Legendary
}

[GlobalClass]
public partial class EventBus : Node
{
    private static EventBus? _instance;
    [Signal]
    public delegate void AegisTalkbackChangedEventHandler(string category, string message, string gambitId);
    [Signal]
    public delegate void HordePlanChangedEventHandler(int wave, int enemies, string arenaId, bool worldBossEligible, int sendaIndex);
    [Signal]
    public delegate void WorldEventChangedEventHandler(bool active, string bossId, int nextUnixSeconds);
    [Signal]
    public delegate void BossCountdownDueEventHandler(string bossId, long targetUnixSeconds);
    [Signal]
    public delegate void PlayerProfileChangedEventHandler(string profileJson);
    [Signal]
    public delegate void HordeWaveStartedEventHandler(int wave, int enemyCount, int difficulty);
    [Signal]
    public delegate void HordeWaveProgressEventHandler(int wave, int spawned, int total, int active);
    [Signal]
    public delegate void HordeWaveCompletedEventHandler(int wave);
    [Signal]
    public delegate void HordeBossSpawnedEventHandler(int wave, string enemyId);
    [Signal]
    public delegate void HordeMilestoneStartedEventHandler(int wave);
    [Signal]
    public delegate void HordeMilestoneResolvedEventHandler(int wave, int scoreBonus);
    [Signal]
    public delegate void PvPvEBossHealthChangedEventHandler(float current, float maximum);
    [Signal]
    public delegate void PvPvEBossDefeatedEventHandler(int winningTeamIndex);

    public static EventBus Instance =>
        _instance ?? throw new InvalidOperationException("EventBus is not initialized.");

    public event Action<CharacterBody3D>? OnSquadMemberSwitched;
    public event Action<ItemRarity, string>? OnLootDropped;
    public event Action<string, float>? OnStatChanged;
    public event Action<string>? OnGambitExecuted;
    public event Action<string>? OnErrorLogged;
    public event Action<int, int, int>? OnHordeWaveStarted;
    public event Action<int, int, int, int>? OnHordeWaveProgress;
    public event Action<int>? OnHordeWaveCompleted;
    public event Action<int, string>? OnHordeBossSpawned;
    public event Action<int>? OnHordeMilestoneStarted;
    public event Action<int, int>? OnHordeMilestoneResolved;
    public event Action<string>? OnHordePermanentBossRewardGranted;
    public event Action<WorldEventSnapshot>? OnWorldEventChanged;
    public event Action<string, long>? OnBossCountdownDue;
    public event Action<HordeWavePlan>? OnHordePlanChanged;
    public event Action<AegisTalkback>? OnAegisTalkback;
    public event Action<PlayerProfileSaveData>? OnPlayerProfileChanged;
    public event Action<long, int, int>? OnPvPvETeamAssigned;
    public event Action<int>? OnPvPvETeamEliminated;
    public event Action<int>? OnPvPvEMatchWon;
    public event Action<float, float>? OnPvPvEBossHealthChanged;
    public event Action<int>? OnPvPvEBossDefeated;
    public event Action<string>? OnPvPvEMinibossEventReceived;
    public event Action<int>? OnPvPvECoverDestroyed;

    public override void _EnterTree()
    {
        if (_instance is not null && _instance != this)
        {
            GD.PushError("[EventBus] A duplicate instance was rejected.");
            QueueFree();
            return;
        }

        _instance = this;
    }

    public override void _ExitTree()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    public void EmitSquadMemberSwitched(CharacterBody3D newMember)
    {
        ArgumentNullException.ThrowIfNull(newMember);
        OnSquadMemberSwitched?.Invoke(newMember);
    }

    public void EmitLootDropped(ItemRarity rarity, string itemName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemName);
        OnLootDropped?.Invoke(rarity, itemName);
    }

    public void EmitStatChanged(string statName, float value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(statName);
        OnStatChanged?.Invoke(statName, value);
    }

    public void EmitGambitExecuted(string gambitName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gambitName);
        OnGambitExecuted?.Invoke(gambitName);
    }

    public void EmitErrorLogged(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        OnErrorLogged?.Invoke(message);
    }

    public void EmitHordeWaveStarted(int wave, int enemyCount, int difficulty)
    {
        OnHordeWaveStarted?.Invoke(wave, enemyCount, difficulty);
        EmitSignal(SignalName.HordeWaveStarted, wave, enemyCount, difficulty);
    }

    public void EmitHordeWaveProgress(int wave, int spawned, int total, int active)
    {
        OnHordeWaveProgress?.Invoke(wave, spawned, total, active);
        EmitSignal(SignalName.HordeWaveProgress, wave, spawned, total, active);
    }

    public void EmitHordeWaveCompleted(int wave)
    {
        OnHordeWaveCompleted?.Invoke(wave);
        EmitSignal(SignalName.HordeWaveCompleted, wave);
    }

    public void EmitHordeBossSpawned(int wave, string enemyId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(enemyId);
        OnHordeBossSpawned?.Invoke(wave, enemyId);
        EmitSignal(SignalName.HordeBossSpawned, wave, enemyId);
    }

    public void EmitHordeMilestoneStarted(int wave)
    {
        if (wave <= 0)
            throw new ArgumentOutOfRangeException(nameof(wave));
        OnHordeMilestoneStarted?.Invoke(wave);
        EmitSignal(SignalName.HordeMilestoneStarted, wave);
    }

    public void EmitHordeMilestoneResolved(int wave, int scoreBonus)
    {
        if (wave <= 0 || scoreBonus < 0)
            throw new ArgumentOutOfRangeException(nameof(wave));
        OnHordeMilestoneResolved?.Invoke(wave, scoreBonus);
        EmitSignal(SignalName.HordeMilestoneResolved, wave, scoreBonus);
    }

    public void EmitHordePermanentBossRewardGranted(string payloadJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadJson);
        OnHordePermanentBossRewardGranted?.Invoke(payloadJson);
    }

    public void EmitWorldEventChanged(WorldEventSnapshot snapshot)
    {
        OnWorldEventChanged?.Invoke(snapshot);
        EmitSignal(SignalName.WorldEventChanged,
            snapshot.IsActive,
            snapshot.BossId,
            snapshot.NextUnixSeconds > int.MaxValue ? int.MaxValue : (int)snapshot.NextUnixSeconds);
    }

    public void EmitBossCountdownDue(string bossId, long targetUnixSeconds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(bossId);
        if (targetUnixSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(targetUnixSeconds));

        OnBossCountdownDue?.Invoke(bossId, targetUnixSeconds);
        EmitSignal(SignalName.BossCountdownDue, bossId, targetUnixSeconds);
    }

    public void EmitHordePlanChanged(HordeWavePlan plan)
    {
        OnHordePlanChanged?.Invoke(plan);
        EmitSignal(SignalName.HordePlanChanged,
            plan.Wave,
            plan.TargetActiveEnemies,
            plan.ArenaId,
            plan.WorldBossEligible,
            plan.SendaIndex);
    }

    public void EmitAegisTalkback(AegisTalkback talkback)
    {
        OnAegisTalkback?.Invoke(talkback);
        EmitSignal(SignalName.AegisTalkbackChanged,
            talkback.Category,
            talkback.Message,
            talkback.GambitId);
    }

    public void EmitPlayerProfileChanged(PlayerProfileSaveData profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        OnPlayerProfileChanged?.Invoke(profile.Clone());
        EmitSignal(SignalName.PlayerProfileChanged,
            JsonSerializer.Serialize(profile.Clone()));
    }

    public void EmitPvPvETeamAssigned(long peerId, int teamIndex, int slotIndex) =>
        OnPvPvETeamAssigned?.Invoke(peerId, teamIndex, slotIndex);

    public void EmitPvPvETeamEliminated(int teamIndex) =>
        OnPvPvETeamEliminated?.Invoke(teamIndex);

    public void EmitPvPvEMatchWon(int teamIndex) =>
        OnPvPvEMatchWon?.Invoke(teamIndex);

    public void EmitPvPvEBossHealthChanged(float current, float maximum)
    {
        OnPvPvEBossHealthChanged?.Invoke(current, maximum);
        EmitSignal(SignalName.PvPvEBossHealthChanged, current, maximum);
    }

    public void EmitPvPvEBossDefeated(int winningTeamIndex)
    {
        OnPvPvEBossDefeated?.Invoke(winningTeamIndex);
        EmitSignal(SignalName.PvPvEBossDefeated, winningTeamIndex);
    }

    public void EmitPvPvEMinibossEventReceived(string payloadJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(payloadJson);
        OnPvPvEMinibossEventReceived?.Invoke(payloadJson);
    }

    public void EmitPvPvECoverDestroyed(int coverIndex) =>
        OnPvPvECoverDestroyed?.Invoke(coverIndex);
}
