using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public sealed class SalvageAndWorkshop
{
    private readonly Dictionary<string, int> _salvageParts;
    private readonly Dictionary<string, int> _attachmentLevels;

    public SalvageAndWorkshop()
    {
        _salvageParts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["receiver_parts"] = 0,
            ["barrel_components"] = 0,
            ["sights"] = 0
        };

        _attachmentLevels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["muzzle_brake"] = 0,
            ["underbarrel_grip"] = 0,
            ["scope"] = 0
        };
    }

    public IReadOnlyDictionary<string, int> SalvageParts => _salvageParts;
    public IReadOnlyDictionary<string, int> AttachmentLevels => _attachmentLevels;

    public bool RecycleWeapon(string weaponId, int quantity = 1)
    {
        if (string.IsNullOrWhiteSpace(weaponId) || quantity <= 0)
        {
            return false;
        }

        _salvageParts["receiver_parts"] += Math.Max(1, quantity);
        _salvageParts["barrel_components"] += Math.Max(1, quantity);
        return true;
    }

    public bool UpgradeAttachment(string attachmentId, int maxLevel = 5)
    {
        if (string.IsNullOrWhiteSpace(attachmentId))
        {
            return false;
        }

        if (!_attachmentLevels.TryGetValue(attachmentId, out int level))
        {
            _attachmentLevels[attachmentId] = 0;
            level = 0;
        }

        if (level >= maxLevel)
        {
            return false;
        }

        _attachmentLevels[attachmentId] = level + 1;
        if (!_salvageParts.TryGetValue("receiver_parts", out int receiverParts))
        {
            receiverParts = 0;
        }

        _salvageParts["receiver_parts"] = Math.Max(0, receiverParts - 1);
        return true;
    }

    public int GetAttachmentLevel(string attachmentId)
    {
        if (string.IsNullOrWhiteSpace(attachmentId))
        {
            return 0;
        }

        return _attachmentLevels.TryGetValue(attachmentId, out int level) ? level : 0;
    }

    public bool CanUpgradeAttachment(string attachmentId, int maxLevel = 5)
    {
        if (string.IsNullOrWhiteSpace(attachmentId))
        {
            return false;
        }

        return GetAttachmentLevel(attachmentId) < maxLevel;
    }

    public Godot.Collections.Dictionary ExportState()
    {
        Godot.Collections.Dictionary state = new();
        foreach (KeyValuePair<string, int> part in _salvageParts)
        {
            state[part.Key] = part.Value;
        }

        foreach (KeyValuePair<string, int> level in _attachmentLevels)
        {
            state[$"attachment_{level.Key}_level"] = level.Value;
        }

        return state;
    }
}
