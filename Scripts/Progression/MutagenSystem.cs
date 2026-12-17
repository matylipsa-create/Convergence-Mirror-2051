using System;
using System.Collections.Generic;
using Godot;

namespace Sinerys.Vision.Progression;

[GlobalClass]
public partial class MutagenSystem : Node
{
    [Signal]
    public delegate void MutagenActivatedEventHandler(string mutagenId, int level);

    [Signal]
    public delegate void MutagenDeactivatedEventHandler(string mutagenId);

    [Signal]
    public delegate void EveChangedEventHandler(float current, float max);

    [Signal]
    public delegate void MutagenLevelUpEventHandler(string mutagenId, int newLevel);

    [Signal]
    public delegate void ActiveMutagenChangedEventHandler(string mutagenId, int level);

    [Signal]
    public delegate void MutagenCooldownChangedEventHandler(string mutagenId, float remaining, float duration);

    [Signal]
    public delegate void AnomalyBreachRequestedEventHandler(
        Vector3 origin,
        float radius,
        float damage,
        float duration);

    [Signal]
    public delegate void EquippedSubMutagenChangedEventHandler(string mutagenId, string subMutagenId);

    [Signal]
    public delegate void AllyRevivedEventHandler(Node3D ally);

    [Export(PropertyHint.Range, "1.0,1000.0,1.0")]
    public float MaxEve { get; set; } = 100.0f;

    [Export(PropertyHint.Range, "0.0,100.0,0.1")]
    public float EveRegenPerSecond { get; set; } = 2.0f;

    public float CurrentEve { get; private set; } = 100.0f;
    public string ActiveMutagenId { get; private set; } = string.Empty;

    private readonly Dictionary<string, int> _mutagenXp = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _mutagenLevels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _cooldowns = new(StringComparer.Ordinal);
    private readonly Dictionary<string, float> _activeEffects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _equippedSubMutagens = new(StringComparer.Ordinal);
    private readonly List<string> _expiredCooldowns = new();
    private readonly List<string> _expiredEffects = new();
    private readonly List<KeyValuePair<string, float>> _cooldownUpdates = new();
    private readonly List<KeyValuePair<string, float>> _activeEffectUpdates = new();
    private MutagenCatalog? _catalog;

    public override void _Ready()
    {
        if (!float.IsFinite(MaxEve) || MaxEve <= 0.0f)
            throw new InvalidOperationException("MaxEve must be finite and greater than zero.");
        if (!float.IsFinite(EveRegenPerSecond) || EveRegenPerSecond < 0.0f)
            throw new InvalidOperationException("EveRegenPerSecond must be finite and non-negative.");

        _catalog = MutagenCatalog.LoadDefault();
        int maxTrackedMutagens = _catalog.Mutagens.Count;
        _expiredCooldowns.EnsureCapacity(maxTrackedMutagens);
        _expiredEffects.EnsureCapacity(maxTrackedMutagens);
        _cooldownUpdates.EnsureCapacity(maxTrackedMutagens);
        _activeEffectUpdates.EnsureCapacity(maxTrackedMutagens);
        CurrentEve = MaxEve;
    }

    public override void _Process(double delta)
    {
        float deltaSeconds = (float)delta;
        if (CurrentEve < MaxEve && EveRegenPerSecond > 0.0f)
        {
            float previousEve = CurrentEve;
            CurrentEve = Mathf.Min(MaxEve, CurrentEve + EveRegenPerSecond * deltaSeconds);
            if (!Mathf.IsEqualApprox(previousEve, CurrentEve))
                EmitSignal(SignalName.EveChanged, CurrentEve, MaxEve);
        }

        _expiredCooldowns.Clear();
        _cooldownUpdates.Clear();
        foreach (KeyValuePair<string, float> cooldown in _cooldowns)
        {
            string id = cooldown.Key;
            MutagenDefinition definition = GetDefinition(id);
            float remaining = Mathf.Max(0.0f, cooldown.Value - deltaSeconds);
            if (remaining <= 0.0f)
                _expiredCooldowns.Add(id);
            else
                _cooldownUpdates.Add(new KeyValuePair<string, float>(id, remaining));

            if (id == ActiveMutagenId)
                EmitSignal(SignalName.MutagenCooldownChanged, id, remaining, definition.Cooldown);
        }
        foreach (KeyValuePair<string, float> update in _cooldownUpdates)
            _cooldowns[update.Key] = update.Value;
        foreach (string id in _expiredCooldowns)
            _cooldowns.Remove(id);

        _expiredEffects.Clear();
        _activeEffectUpdates.Clear();
        foreach (KeyValuePair<string, float> activeEffect in _activeEffects)
        {
            float remaining = activeEffect.Value - deltaSeconds;
            if (remaining <= 0.0f)
                _expiredEffects.Add(activeEffect.Key);
            else
                _activeEffectUpdates.Add(new KeyValuePair<string, float>(activeEffect.Key, remaining));
        }
        foreach (KeyValuePair<string, float> update in _activeEffectUpdates)
            _activeEffects[update.Key] = update.Value;

        foreach (string id in _expiredEffects)
        {
            _activeEffects.Remove(id);
            EmitSignal(SignalName.MutagenDeactivated, id);
        }
    }

    public bool SetActiveMutagen(string mutagenId)
    {
        MutagenCatalog catalog = GetCatalog();
        if (!catalog.TryGetMutagen(mutagenId, out _))
            return false;

        ActiveMutagenId = mutagenId;
        EmitSignal(SignalName.ActiveMutagenChanged, mutagenId, GetLevel(mutagenId));
        return true;
    }

    public bool CycleMutagen()
    {
        IReadOnlyList<MutagenDefinition> mutagens = GetCatalog().Mutagens;
        if (mutagens.Count == 0)
            return false;

        int currentIndex = -1;
        for (int index = 0; index < mutagens.Count; index++)
        {
            if (mutagens[index].Id == ActiveMutagenId)
            {
                currentIndex = index;
                break;
            }
        }

        int nextIndex = currentIndex < 0 ? 0 : (currentIndex + 1) % mutagens.Count;
        return SetActiveMutagen(mutagens[nextIndex].Id);
    }

    public bool EquipSubMutagen(string mutagenId, string subMutagenId)
    {
        MutagenDefinition definition = GetDefinition(mutagenId);
        if (!definition.AllowedSubMutagens.Contains(subMutagenId))
            return false;

        _equippedSubMutagens[mutagenId] = subMutagenId;
        EmitSignal(SignalName.EquippedSubMutagenChanged, mutagenId, subMutagenId);
        return true;
    }

    public string GetEquippedSubMutagen(string mutagenId)
    {
        _ = GetDefinition(mutagenId);
        return _equippedSubMutagens.TryGetValue(mutagenId, out string? id)
            ? id
            : string.Empty;
    }

    public void NotifyAllyRevived(Node3D ally)
    {
        ArgumentNullException.ThrowIfNull(ally);
        EmitSignal(SignalName.AllyRevived, ally);
    }

    public bool TryActivate(string mutagenId)
    {
        if (!GetCatalog().TryGetMutagen(mutagenId, out MutagenDefinition definition))
            return false;
        if (_cooldowns.TryGetValue(mutagenId, out float cooldownRemaining) &&
            cooldownRemaining > 0.0f)
        {
            return false;
        }
        float eveCost = GetAdjustedEveCost(mutagenId, definition.EveCost);
        if (CurrentEve < eveCost)
            return false;

        SetEve(CurrentEve - eveCost);
        int level = RegisterUse(mutagenId);
        MutagenLevelDefinition levelData = definition.Levels[level - 1];
        _cooldowns[mutagenId] = definition.Cooldown;
        _activeEffects[mutagenId] = levelData.Duration;
        EmitSignal(
            SignalName.MutagenCooldownChanged,
            mutagenId,
            definition.Cooldown,
            definition.Cooldown);
        EmitSignal(SignalName.MutagenActivated, mutagenId, level);
        return true;
    }

    public void Deactivate(string mutagenId)
    {
        if (_activeEffects.Remove(mutagenId))
            EmitSignal(SignalName.MutagenDeactivated, mutagenId);
    }

    public bool TryRestoreEve(float amount)
    {
        if (!float.IsFinite(amount) || amount <= 0.0f)
            return false;
        if (CurrentEve >= MaxEve)
            return false;

        float previousEve = CurrentEve;
        SetEve(Mathf.Min(MaxEve, CurrentEve + amount));
        return CurrentEve > previousEve;
    }

    public int RegisterUse(string mutagenId)
    {
        MutagenDefinition definition = GetDefinition(mutagenId);
        int previousLevel = GetLevel(mutagenId);
        int newXp = checked(GetExperience(mutagenId) + 1);
        _mutagenXp[mutagenId] = newXp;
        int newLevel = CalculateLevel(definition, newXp);
        if (newLevel > previousLevel)
        {
            _mutagenLevels[mutagenId] = newLevel;
            EmitSignal(SignalName.MutagenLevelUp, mutagenId, newLevel);
        }

        return newLevel;
    }

    public bool ApplyAmplifierStone(string mutagenId, int tier)
    {
        MutagenDefinition definition = GetDefinition(mutagenId);
        if (tier is < 1 or > 5)
            throw new ArgumentOutOfRangeException(nameof(tier), "Amplifier tier must be between 1 and 5.");

        int currentLevel = GetLevel(mutagenId);
        int newLevel = Math.Min(5, currentLevel + tier);
        if (newLevel == currentLevel)
            return false;

        int requiredXp = definition.Levels[newLevel - 1].XpRequired;
        _mutagenXp[mutagenId] = Math.Max(requiredXp, GetExperience(mutagenId));
        _mutagenLevels[mutagenId] = newLevel;
        EmitSignal(SignalName.MutagenLevelUp, mutagenId, newLevel);
        return true;
    }

    public int GetLevel(string mutagenId)
    {
        MutagenDefinition definition = GetDefinition(mutagenId);
        return _mutagenLevels.TryGetValue(mutagenId, out int level)
            ? level
            : CalculateLevel(definition, GetExperience(mutagenId));
    }

    public int GetExperience(string mutagenId)
    {
        _ = GetDefinition(mutagenId);
        return _mutagenXp.TryGetValue(mutagenId, out int experience) ? experience : 0;
    }

    public float GetCooldownRemaining(string mutagenId)
    {
        _ = GetDefinition(mutagenId);
        return _cooldowns.TryGetValue(mutagenId, out float remaining) ? remaining : 0.0f;
    }

    public float GetActiveEffectRemaining(string mutagenId) =>
        _activeEffects.TryGetValue(mutagenId, out float remaining) ? remaining : 0.0f;

    public MutagenDefinition GetDefinition(string mutagenId)
    {
        if (!GetCatalog().TryGetMutagen(mutagenId, out MutagenDefinition definition))
            throw new KeyNotFoundException($"Unknown mutagen '{mutagenId}'.");
        return definition;
    }

    public MutagenLevelDefinition GetLevelDefinition(string mutagenId) =>
        GetDefinition(mutagenId).Levels[GetLevel(mutagenId) - 1];

    public void RequestAnomalyBreach(
        Vector3 origin,
        float radius,
        float damage,
        float duration)
    {
        if (!IsFinite(origin) || !float.IsFinite(radius) || radius <= 0.0f ||
            !float.IsFinite(damage) || damage < 0.0f ||
            !float.IsFinite(duration) || duration <= 0.0f)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), "Anomaly breach values are invalid.");
        }

        EmitSignal(SignalName.AnomalyBreachRequested, origin, radius, damage, duration);
    }

    public MutagenCatalog GetCatalog() =>
        _catalog ?? throw new InvalidOperationException("MutagenSystem has not completed _Ready.");

    private static int CalculateLevel(MutagenDefinition definition, int experience)
    {
        int level = 1;
        foreach (MutagenLevelDefinition levelDefinition in definition.Levels)
        {
            if (experience < levelDefinition.XpRequired)
                break;
            level = levelDefinition.Level;
        }

        return level;
    }

    private float GetAdjustedEveCost(string mutagenId, float baseCost)
    {
        string subMutagenId = GetEquippedSubMutagen(mutagenId);
        if (subMutagenId.Length == 0 ||
            !GetCatalog().TryGetSubMutagen(subMutagenId, out SubMutagenDefinition subMutagen) ||
            !subMutagen.Modifiers.TryGetValue("eveCostMultiplier", out float multiplier))
        {
            return baseCost;
        }

        if (!float.IsFinite(multiplier) || multiplier <= 0.0f)
            throw new InvalidOperationException($"Sub-mutagen '{subMutagenId}' has an invalid EVE cost modifier.");
        return baseCost * multiplier;
    }

    private void SetEve(float amount)
    {
        CurrentEve = Mathf.Clamp(amount, 0.0f, MaxEve);
        EmitSignal(SignalName.EveChanged, CurrentEve, MaxEve);
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
