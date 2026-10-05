using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness.Campaign;

public partial class CampRecruitmentAndTrainingDirector : Node
{
    [Export]
    public int AvailableCivilianPool { get; private set; } = 0;

    private readonly Dictionary<string, int> _trainedUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Scout"] = 0,
        ["WorkshopEngineer"] = 0,
        ["HordeDefender"] = 0
    };

    public IReadOnlyDictionary<string, int> TrainedUnits => _trainedUnits;

    public void AddCivilians(int count)
    {
        if (count <= 0)
        {
            return;
        }

        AvailableCivilianPool += count;
    }

    public bool TrainUnit(string unitType, int pointCost, int currentScore)
    {
        if (string.IsNullOrWhiteSpace(unitType))
        {
            return false;
        }

        if (AvailableCivilianPool <= 0)
        {
            return false;
        }

        if (currentScore < pointCost)
        {
            return false;
        }

        if (!_trainedUnits.TryGetValue(unitType, out _))
        {
            return false;
        }

        AvailableCivilianPool--;
        _trainedUnits[unitType]++;
        return true;
    }

    public int GetTrainingCount(string unitType)
    {
        if (string.IsNullOrWhiteSpace(unitType))
        {
            return 0;
        }

        return _trainedUnits.TryGetValue(unitType, out int count) ? count : 0;
    }
}
