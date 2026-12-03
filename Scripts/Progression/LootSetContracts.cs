using System;
using System.Collections.Generic;
using Sinerys.Core.Persistence;

namespace Convergence.Progression;

public readonly record struct LootDrop(
	string ItemId,
	string PartId,
	int Quantity,
	int Rank);

public readonly record struct SetBonus(
	string SetId,
	int RequiredPieces,
	string EffectId,
	float EffectMultiplier);

public sealed class LootSetSystem
{
	private readonly PlayerProfileSaveData _profile;

	public LootSetSystem(PlayerProfileSaveData? profile = null)
	{
		_profile = profile ?? new PlayerProfileSaveData();
	}

	public IReadOnlyDictionary<string, int> Inventory => _profile.Loot;

	public void Add(LootDrop drop)
	{
		if (string.IsNullOrWhiteSpace(drop.ItemId) || drop.Quantity <= 0)
			throw new ArgumentException("Loot drop is invalid.");
		_profile.Loot.TryGetValue(drop.ItemId, out int previous);
		_profile.Loot[drop.ItemId] = checked(previous + drop.Quantity);
		_profile.Parts.TryGetValue(drop.PartId, out int previousPart);
		if (!string.IsNullOrWhiteSpace(drop.PartId))
			_profile.Parts[drop.PartId] = checked(previousPart + drop.Quantity);
	}

	public static SetBonus[] GetSetBonuses(string setId)
	{
		if (string.IsNullOrWhiteSpace(setId))
			throw new ArgumentException("Set ID is required.", nameof(setId));
		return setId switch
		{
			"mirror_guard" => new[]
			{
				new SetBonus(setId, 2, "armor_rating", 1.10f),
				new SetBonus(setId, 4, "parry_window", 1.15f)
			},
			"aegis_synapse" => new[]
			{
				new SetBonus(setId, 2, "gambit_cooldown", 0.90f),
				new SetBonus(setId, 4, "fusion_duration", 1.20f)
			},
			_ => Array.Empty<SetBonus>()
		};
	}

	public bool TryCraft(string resultItemId, IReadOnlyDictionary<string, int> costs)
	{
		if (string.IsNullOrWhiteSpace(resultItemId) ||
			costs is null || costs.Count == 0)
			return false;
		foreach ((string _, int quantity) in costs)
		{
			if (quantity <= 0)
				return false;
		}
		foreach ((string costId, int costQuantity) in costs)
		{
			_profile.Loot.TryGetValue(costId, out int available);
			if (available < costQuantity)
				return false;
		}
		foreach ((string costId, int costQuantity) in costs)
		{
			int remaining = _profile.Loot[costId] - costQuantity;
			if (remaining == 0)
				_profile.Loot.Remove(costId);
			else
				_profile.Loot[costId] = remaining;
		}
		_profile.Weapons.TryGetValue(resultItemId, out int previous);
		_profile.Weapons[resultItemId] = previous + 1;
		return true;
	}
}
