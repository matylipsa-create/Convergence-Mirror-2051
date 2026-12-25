using System;
using System.Collections.Generic;
using Convergence.Core;
using Godot;

namespace Convergence.Modes.Horde;

public enum LootRarity
{
    Common,
    Rare,
    Epic,
    Legendary
}

public partial class HordeLootAndScoringSystem : Node, ISynapseAgent
{
    public const string HordeGroupName = "HordeLootAndScoringSystems";
    public const int WavesPerScoreMultiplierStep = 3;
    public const int Wave100RewardThresholdPoints = 1_500;
    public const int Wave100RewardBonusPoints = 1_500;
    public const float ScoreMultiplierPerWaveStep = 0.9f;

    private readonly HashSet<string> _unlockedPassives = new(StringComparer.Ordinal);
    private int _currentScore;
    private int _currentPoints;
    private int _unbankedPoints;
    private int _killStreak;
    private int _parryCount;
    private int _counterCount;
    private int _iFrameEscapes;
    private int _harpoonCombos;
    private int _droneScans;
    private float _comboMultiplier = 1.0f;
    private float _comboTimer;
    private float _waveScoreMultiplier = 1.0f;

    public string AgentName => "Horde_Loot_Scoring_System";
    public AgentBias Bias => AgentBias.Gameplay;
    public bool IsActive { get; set; } = true;
    public int CurrentScore => _currentScore;
    public int CurrentPoints => _currentPoints;
    public int UnbankedPoints => _unbankedPoints;
    public int KillStreak => _killStreak;
    public int ParryCount => _parryCount;
    public int CounterCount => _counterCount;
    public int IFrameEscapeCount => _iFrameEscapes;
    public int HarpoonComboCount => _harpoonCombos;
    public int DroneScanCount => _droneScans;
    public float ComboMultiplier => _comboMultiplier;
    public float WaveScoreMultiplier => _waveScoreMultiplier;
    public IReadOnlyCollection<string> UnlockedPassives => _unlockedPassives;
    public bool HasPassive(string passiveId)
    {
        if (string.IsNullOrWhiteSpace(passiveId))
            throw new ArgumentException("Passive ID is required.", nameof(passiveId));
        return _unlockedPassives.Contains(passiveId);
    }

    [Export(PropertyHint.Range, "0.1,60.0,0.1")]
    public float ComboDecayTime { get; set; } = 3.0f;

    [Signal]
    public delegate void ScoreChangedEventHandler(int score, int points);

    [Signal]
    public delegate void ComboChangedEventHandler(int killStreak, float multiplier);

    [Signal]
    public delegate void PassiveUnlockedEventHandler(string passiveId);

    [Signal]
    public delegate void LootDroppedEventHandler(int rarity, Vector3 position, Color color, int pointValue);

    [Signal]
    public delegate void LootCollectedEventHandler(int rarity, int pointsAwarded);

    public override void _Ready()
    {
        ValidateConfiguration();
        AddToGroup(HordeGroupName);
    }

    public void InitializeSynapse()
    {
        ValidateConfiguration();
        _currentScore = 0;
        _currentPoints = 0;
        _unbankedPoints = 0;
        _killStreak = 0;
        _parryCount = 0;
        _counterCount = 0;
        _iFrameEscapes = 0;
        _harpoonCombos = 0;
        _droneScans = 0;
        _comboMultiplier = 1.0f;
        _comboTimer = 0.0f;
        _unlockedPassives.Clear();
        GD.Print($"[{AgentName}] Sistema de loot y puntaje inicializado.");
        EmitSignal(SignalName.ScoreChanged, _currentScore, _currentPoints);
        EmitSignal(SignalName.ComboChanged, _killStreak, _comboMultiplier);
    }

    public void SynapseProcess(double delta, GlobalTelemetry telemetry)
    {
        if (!double.IsFinite(delta) || delta < 0.0 || delta > float.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(delta), "Delta must be finite and non-negative.");
        }

        if (_killStreak == 0)
        {
            return;
        }

        _comboTimer -= (float)delta;
        if (_comboTimer <= 0.0f)
        {
            ResetCombo();
        }
    }

    public void OnEnemyKilled(int basePoints, Vector3 deathPosition)
    {
        if (basePoints < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(basePoints), "Base points must be non-negative.");
        }

        if (!float.IsFinite(deathPosition.X) ||
            !float.IsFinite(deathPosition.Y) ||
            !float.IsFinite(deathPosition.Z))
        {
            throw new ArgumentOutOfRangeException(nameof(deathPosition), "Death position must be finite.");
        }

        if (_killStreak < int.MaxValue)
        {
            _killStreak++;
        }

        _comboTimer = ComboDecayTime;
        _comboMultiplier = Mathf.Min(1.0f + (_killStreak * 0.1f), 3.0f);

        long scoreDelta = (long)Math.Round(
            basePoints * (double)_comboMultiplier * _waveScoreMultiplier);
        int earnedPoints = (int)Math.Min(int.MaxValue, Math.Round(scoreDelta * 0.5));
        _currentScore = SaturatingAdd(_currentScore, scoreDelta);
        _currentPoints = SaturatingAdd(_currentPoints, earnedPoints);
        _unbankedPoints = SaturatingAdd(_unbankedPoints, earnedPoints);

        EmitSignal(SignalName.ScoreChanged, _currentScore, _currentPoints);
        EmitSignal(SignalName.ComboChanged, _killStreak, _comboMultiplier);

        LootRarity rarity = RollLootRarity();
        DropLoot(rarity, deathPosition);
        CheckPassiveUnlocks();
    }

    public static float CalculateWaveScoreMultiplier(int wave)
    {
        if (wave <= 0)
            throw new ArgumentOutOfRangeException(nameof(wave));

        return Mathf.Pow(
            ScoreMultiplierPerWaveStep,
            wave / (float)WavesPerScoreMultiplierStep);
    }

    public void SetWaveScoreMultiplier(float multiplier)
    {
        if (!float.IsFinite(multiplier) || multiplier <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(multiplier));
        _waveScoreMultiplier = multiplier;
    }

    public int GrantWave100MilestoneReward(Vector3 position)
    {
        if (!float.IsFinite(position.X) ||
            !float.IsFinite(position.Y) ||
            !float.IsFinite(position.Z))
        {
            throw new ArgumentOutOfRangeException(nameof(position));
        }

        int scoreBonus = CalculateWave100ScoreBonus(_currentPoints);
        int pointsNeeded = scoreBonus / 2;
        _currentScore = SaturatingAdd(_currentScore, scoreBonus);
        _currentPoints = SaturatingAdd(_currentPoints, pointsNeeded);
        _unbankedPoints = SaturatingAdd(_unbankedPoints, pointsNeeded);
        DropLoot(LootRarity.Legendary, position);
        EmitSignal(SignalName.ScoreChanged, _currentScore, _currentPoints);
        CheckPassiveUnlocks();
        return scoreBonus;
    }

    public static int CalculateWave100ScoreBonus(int currentPoints)
    {
        if (currentPoints < 0)
            throw new ArgumentOutOfRangeException(nameof(currentPoints));
        int thresholdGap = Math.Max(0, Wave100RewardThresholdPoints - currentPoints);
        return Math.Max(Wave100RewardBonusPoints, thresholdGap) * 2;
    }

    public int GetCurrentScore() => _currentScore;
    public int GetCurrentPoints() => _currentPoints;
    public float GetComboMultiplier() => _comboMultiplier;
    public int GetKillStreak() => _killStreak;

    public void MarkPointsBanked(int amount)
    {
        if (amount < 0 || amount > _unbankedPoints)
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount), "Banked points must be within the unbanked points balance.");
        }

        _unbankedPoints -= amount;
    }

    public void OnParry()
    {
        _parryCount = IncrementCount(_parryCount);
        GD.Print($"[{AgentName}] Parry #{_parryCount}");
        EmitSignal(SignalName.ScoreChanged, _currentScore, _currentPoints);
        CheckPassiveUnlocks();
    }

    public void OnCounter()
    {
        _counterCount = IncrementCount(_counterCount);
        GD.Print($"[{AgentName}] Counter #{_counterCount}");
        CheckPassiveUnlocks();
    }

    public void OnIFrameEscape()
    {
        _iFrameEscapes = IncrementCount(_iFrameEscapes);
        GD.Print($"[{AgentName}] Escapada por i-frames #{_iFrameEscapes}");
        CheckPassiveUnlocks();
    }

    public void OnHarpoonCombo()
    {
        _harpoonCombos = IncrementCount(_harpoonCombos);
        GD.Print($"[{AgentName}] Combo de arpón #{_harpoonCombos}");
        CheckPassiveUnlocks();
    }

    public void OnDroneScanSuccess()
    {
        _droneScans = IncrementCount(_droneScans);
        GD.Print($"[{AgentName}] Escaneo de dron exitoso #{_droneScans}");
        CheckPassiveUnlocks();
    }

    public void ShutdownSynapse()
    {
        _comboTimer = 0.0f;
    }

    private static int SaturatingAdd(int current, long amount)
    {
        return (int)Math.Clamp(current + amount, 0L, int.MaxValue);
    }

    private static int IncrementCount(int count)
    {
        return count < int.MaxValue ? count + 1 : count;
    }

    private static LootRarity RollLootRarity()
    {
        float roll = GD.Randf();
        if (roll < 0.01f)
        {
            return LootRarity.Legendary;
        }

        if (roll < 0.10f)
        {
            return LootRarity.Epic;
        }

        if (roll < 0.30f)
        {
            return LootRarity.Rare;
        }

        return LootRarity.Common;
    }

    private static Color GetRarityColor(LootRarity rarity)
    {
        return rarity switch
        {
            LootRarity.Common => new Color(0.78f, 0.82f, 0.86f),
            LootRarity.Rare => new Color(0.20f, 0.48f, 1.0f),
            LootRarity.Epic => new Color(0.72f, 0.30f, 0.95f),
            LootRarity.Legendary => new Color(1.0f, 0.66f, 0.12f),
            _ => throw new ArgumentOutOfRangeException(nameof(rarity), "Unknown loot rarity.")
        };
    }

    private static int GetLootPointValue(LootRarity rarity)
    {
        return rarity switch
        {
            LootRarity.Common => 10,
            LootRarity.Rare => 25,
            LootRarity.Epic => 50,
            LootRarity.Legendary => 100,
            _ => throw new ArgumentOutOfRangeException(nameof(rarity), "Unknown loot rarity.")
        };
    }

    private void DropLoot(LootRarity rarity, Vector3 position)
    {
        Node3D lootRoot = GetParent() as Node3D
            ?? throw new InvalidOperationException("Horde loot system must be a child of a Node3D loot root.");
        Color color = GetRarityColor(rarity);
        int pointValue = GetLootPointValue(rarity);
        var pickup = new Area3D
        {
            Name = $"{rarity}Loot",
            CollisionLayer = 0,
            CollisionMask = uint.MaxValue
        };
        pickup.AddChild(new CollisionShape3D
        {
            Shape = new SphereShape3D { Radius = 0.65f }
        });
        pickup.AddChild(new MeshInstance3D
        {
            Name = "Visual",
            Mesh = new SphereMesh { Radius = 0.3f, Height = 0.6f },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = color,
                EmissionEnabled = true,
                Emission = color * 0.45f,
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }
        });

        pickup.BodyEntered += body =>
        {
            if (!body.IsInGroup("Player") && !body.IsInGroup("player"))
            {
                return;
            }

            AwardLootPoints(rarity, pointValue);
            pickup.QueueFree();
        };

        lootRoot.AddChild(pickup);
        pickup.GlobalPosition = position;
        EmitSignal(SignalName.LootDropped, (int)rarity, position, color, pointValue);
    }

    private void AwardLootPoints(LootRarity rarity, int points)
    {
        _currentPoints = SaturatingAdd(_currentPoints, points);
        _unbankedPoints = SaturatingAdd(_unbankedPoints, points);
        EmitSignal(SignalName.ScoreChanged, _currentScore, _currentPoints);
        EmitSignal(SignalName.LootCollected, (int)rarity, points);
        GD.Print($"[{AgentName}] Loot {rarity} recogido: +{points} pts.");
        CheckPassiveUnlocks();
    }

    private void ResetCombo()
    {
        GD.Print($"[{AgentName}] Combo perdido. KillStreak: {_killStreak} -> 0");
        _killStreak = 0;
        _comboMultiplier = 1.0f;
        _comboTimer = 0.0f;
        EmitSignal(SignalName.ComboChanged, _killStreak, _comboMultiplier);
    }

    private void CheckPassiveUnlocks()
    {
        UnlockPassiveAtPoints("RapidFire", 500, "+15% velocidad de disparo.");
        UnlockPassiveAtPoints("ExtendedMag", 1500, "+25% capacidad del cargador.");

        UnlockPassiveAtCount(_killStreak, 15, "IronSkin", "+20% resistencia al daño.");
        UnlockPassiveAtCount(_killStreak, 50, "OmniversalFury", "+30% daño crítico.");

        UnlockPassiveAtCount(_parryCount, 50, "ParryMaster", "Parrys otorgan +10% daño por 5s.");
        UnlockPassiveAtCount(_parryCount, 100, "PerfectDefense", "Parrys perfectos reflejan proyectiles.");
        UnlockPassiveAtCount(_parryCount, 1000, "OmniversalParry", "Parrys otorgan invulnerabilidad por 1s.");

        UnlockPassiveAtCount(_counterCount, 50, "CounterMaster", "Counters otorgan +20% daño.");
        UnlockPassiveAtCount(_iFrameEscapes, 50, "PhaseWalker", "I-frames duran +0.2s.");
        UnlockPassiveAtCount(_harpoonCombos, 10, "HarpoonMaster", "El arpón atrae enemigos en área.");

        UnlockPassiveAtCount(_droneScans, 25, "SkyEyeMaster", "El dron revela loot legendario automáticamente.");
        UnlockPassiveAtCount(_droneScans, 100, "OmniversalAnalysis", "El dron revela puntos débiles de todos los enemigos.");
    }

    private void UnlockPassiveAtCount(int count, int threshold, string passiveId, string description)
    {
        if (count >= threshold)
        {
            UnlockPassive(passiveId, description);
        }
    }

    private void UnlockPassiveAtPoints(string passiveId, int threshold, string description)
    {
        if (_currentPoints >= threshold)
        {
            UnlockPassive(passiveId, description);
        }
    }

    private void UnlockPassive(string passiveId, string description)
    {
        if (!_unlockedPassives.Add(passiveId))
        {
            return;
        }

        GD.Print($"[{AgentName}] ¡PASIVA DESBLOQUEADA! {passiveId}: {description}");
        EmitSignal(SignalName.PassiveUnlocked, passiveId);
    }

    private void ValidateConfiguration()
    {
        if (!float.IsFinite(ComboDecayTime) || ComboDecayTime <= 0.0f)
        {
            throw new InvalidOperationException("Horde combo decay time must be finite and greater than zero.");
        }
    }
}
