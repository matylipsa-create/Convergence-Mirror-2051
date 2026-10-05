using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public enum InsertionMethod
{
    HelicopterRappel,
    Submarine,
    LunarShuttle,
    LandVehicle,
    WaterVehicle,
    AirVehicle
}

public sealed class MissionInsertionPlan
{
    public string MissionId { get; set; } = string.Empty;
    public InsertionMethod Method { get; set; }
    public StringName LandingMark { get; set; } = new("insertion_point");
    public Vector3 LandingPoint { get; set; }
    public string Terrain { get; set; } = "land";
    public bool IsMultiPoint { get; set; }
    public Dictionary<string, Vector3> Waypoints { get; } = new(StringComparer.OrdinalIgnoreCase);
    public DateTimeOffset StartedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class MissionInsertionManager
{
    private readonly List<MissionInsertionPlan> _insertionQueue = new();

    public IReadOnlyList<MissionInsertionPlan> InsertionQueue => _insertionQueue;

    public MissionInsertionPlan? QueueMissionInsertion(
        string missionId,
        InsertionMethod method,
        Vector3 landingPoint,
        string terrain = "land",
        string landingMark = "insertion_point",
        bool isMultiPoint = false)
    {
        if (string.IsNullOrWhiteSpace(missionId))
        {
            return null;
        }

        MissionInsertionPlan plan = new()
        {
            MissionId = missionId,
            Method = method,
            LandingPoint = landingPoint,
            Terrain = string.IsNullOrWhiteSpace(terrain) ? "land" : terrain,
            LandingMark = new StringName(landingMark),
            IsMultiPoint = isMultiPoint,
            StartedAtUtc = DateTimeOffset.UtcNow
        };

        _insertionQueue.Add(plan);
        return plan;
    }

    public bool RegisterWaypoint(string missionId, string waypointName, Vector3 position)
    {
        MissionInsertionPlan? plan = _insertionQueue.Find(candidate => candidate.MissionId == missionId);
        if (plan is null)
        {
            return false;
        }

        plan.Waypoints[waypointName] = position;
        return true;
    }

    public MissionInsertionPlan? GetCurrentPlan()
    {
        return _insertionQueue.Count == 0 ? null : _insertionQueue[^1];
    }

    public bool CompleteInsertion(string missionId)
    {
        int index = _insertionQueue.FindIndex(candidate => candidate.MissionId == missionId);
        if (index < 0)
        {
            return false;
        }

        _insertionQueue.RemoveAt(index);
        return true;
    }

    public Godot.Collections.Array<Godot.Collections.Dictionary> ExportQueueSnapshot()
    {
        Godot.Collections.Array<Godot.Collections.Dictionary> snapshot = new();
        foreach (MissionInsertionPlan plan in _insertionQueue)
        {
            Godot.Collections.Dictionary entry = new()
            {
                ["mission_id"] = plan.MissionId,
                ["method"] = plan.Method.ToString(),
                ["landing_mark"] = plan.LandingMark,
                ["terrain"] = plan.Terrain,
                ["multi_point"] = plan.IsMultiPoint,
                ["landing_point"] = new Godot.Collections.Array<float> { plan.LandingPoint.X, plan.LandingPoint.Y, plan.LandingPoint.Z }
            };

            Godot.Collections.Dictionary waypoints = new();
            foreach (KeyValuePair<string, Vector3> waypoint in plan.Waypoints)
            {
                waypoints[waypoint.Key] = new Godot.Collections.Array<float>
                {
                    waypoint.Value.X,
                    waypoint.Value.Y,
                    waypoint.Value.Z
                };
            }

            entry["waypoints"] = waypoints;
            snapshot.Add(entry);
        }

        return snapshot;
    }
}
