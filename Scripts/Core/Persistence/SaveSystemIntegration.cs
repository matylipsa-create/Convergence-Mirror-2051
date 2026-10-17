using System;
using Godot;
using ConquerOfDarkness.Data;

namespace Sinerys.Core.Persistence;

[GlobalClass]
public partial class SaveSystemIntegration : Node
{
    public static SaveSystemIntegration? Instance { get; private set; }

    private PlayerProgressStore? _progressStore;

    public override void _Ready()
    {
        if (Instance is not null && Instance != this)
            throw new InvalidOperationException("Only one SaveSystemIntegration may exist.");

        _progressStore = GetParent().GetNodeOrNull<PlayerProgressStore>("PlayerProgressStore")
            ?? throw new InvalidOperationException(
                "SaveSystemIntegration requires a PlayerProgressStore sibling node.");
        Instance = this;
    }

    public override void _ExitTree()
    {
        if (Instance == this)
            Instance = null;
    }

    public bool SaveGameProgress() =>
        SaveGameProgress(_progressStore
            ?? throw new InvalidOperationException("SaveSystemIntegration has not initialized."));

    public bool SaveGameProgress(PlayerProgressStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        store.CurrentProgress.Validate();
        if (store.Save())
        {
            GD.Print("[SaveSystemIntegration] Progreso guardado.");
            return true;
        }

        GD.PushError("[SaveSystemIntegration] No se pudo persistir el progreso.");
        return false;
    }

    public bool SaveActOneProgress(int breachesContained, int jinetesDefeated, float totalKarma)
    {
        if (breachesContained < 0)
            throw new ArgumentOutOfRangeException(nameof(breachesContained));
        if (jinetesDefeated < 0)
            throw new ArgumentOutOfRangeException(nameof(jinetesDefeated));
        if (!float.IsFinite(totalKarma))
            throw new ArgumentOutOfRangeException(nameof(totalKarma));

        PlayerProgressStore store = _progressStore
            ?? throw new InvalidOperationException("SaveSystemIntegration has not initialized.");
        PlayerProgressData progress = store.CurrentProgress;
        progress.BreachesContained = breachesContained;
        progress.JinetesDefeated = jinetesDefeated;
        progress.TotalKarma = totalKarma;
        return SaveGameProgress(store);
    }
}
