using System;
using System.Collections.Generic;
using Sinerys.Core.Persistence;

namespace Convergence.Progression;

public enum ProgressionSource
{
	Campaign,
	Horde,
	Event
}

public sealed class ModeProgressionSystem
{
	public const int BaseExperiencePerLevel = 1000;

	private readonly PlayerProfileSaveData _profile;
	private readonly Dictionary<ProgressionSource, ModeMilestoneSaveData> _milestones;

	public ModeProgressionSystem(
		PlayerProfileSaveData? savedProfile,
		IReadOnlyDictionary<string, ModeMilestoneSaveData>? savedMilestones)
	{
		_profile = savedProfile?.Clone() ?? new PlayerProfileSaveData();
		Validate(_profile);
		_milestones = new Dictionary<ProgressionSource, ModeMilestoneSaveData>();
		foreach (ProgressionSource source in Enum.GetValues<ProgressionSource>())
		{
			ModeMilestoneSaveData milestone = new();
			if (savedMilestones is not null &&
				savedMilestones.TryGetValue(source.ToString(), out ModeMilestoneSaveData? saved) &&
				saved is not null)
				milestone = saved;
			_milestones[source] = milestone;
		}
	}

	public PlayerProfileSaveData Profile => _profile;
	public IReadOnlyDictionary<ProgressionSource, ModeMilestoneSaveData> Milestones => _milestones;

	public bool TryGrantExperience(ProgressionSource source, int amount)
	{
		if (!Enum.IsDefined(source))
			throw new ArgumentOutOfRangeException(nameof(source));
		if (amount <= 0)
			throw new ArgumentOutOfRangeException(nameof(amount));

		long experience = (long)_profile.Experience + amount;
		while (experience >= BaseExperiencePerLevel)
		{
			experience -= BaseExperiencePerLevel;
			_profile.Level = checked(_profile.Level + 1);
			_profile.SkillPoints = checked(_profile.SkillPoints + 1);
		}

		if (experience > int.MaxValue)
			throw new InvalidOperationException("Mode experience overflow.");
		_profile.Experience = (int)experience;
		return true;
	}

	public bool TrySpendSkillPoint(string skillId)
	{
		if (string.IsNullOrWhiteSpace(skillId))
			throw new ArgumentException("Skill ID is required.", nameof(skillId));

		if (_profile.SkillPoints <= 0)
			return false;

		_profile.SkillPoints--;
		_profile.Skills.TryGetValue(skillId, out int rank);
		_profile.Skills[skillId] = checked(rank + 1);
		return true;
	}

	public bool HasSkill(string skillId) =>
		_profile.Skills.TryGetValue(skillId, out int rank) && rank > 0;

	public bool HasWeapon(string weaponId) =>
		_profile.Weapons.TryGetValue(weaponId, out int quantity) && quantity > 0;

	public bool HasSetPiece(string setPieceId) =>
		_profile.SetPieces.TryGetValue(setPieceId, out int quantity) && quantity > 0;

	public bool TryAcquireWeapon(string weaponId, int quantity = 1)
	{
		return TryAcquire(_profile.Weapons, weaponId, quantity);
	}

	public bool TryAcquirePart(string partId, int quantity = 1)
	{
		return TryAcquire(_profile.Parts, partId, quantity);
	}

	public bool TryAcquireSetPiece(string setPieceId, int quantity = 1)
	{
		return TryAcquire(_profile.SetPieces, setPieceId, quantity);
	}

	public bool TryEquipWeapon(string weaponId)
	{
		if (!HasWeapon(weaponId) || _profile.EquippedWeapons.Contains(weaponId))
			return false;
		_profile.EquippedWeapons.Add(weaponId);
		return true;
	}

	public bool TryEquipGambit(string gambitId)
	{
		if (string.IsNullOrWhiteSpace(gambitId) ||
			_profile.EquippedGambits.Contains(gambitId))
			return false;
		_profile.EquippedGambits.Add(gambitId);
		return true;
	}

	public void RecordMilestone(ProgressionSource source, Action<ModeMilestoneSaveData> update)
	{
		ArgumentNullException.ThrowIfNull(update);
		update(_milestones[source]);
	}

	public void Export(PlayerProfileSaveData destination)
	{
		PlayerProfileSaveData snapshot = _profile.Clone();
		destination.Level = snapshot.Level;
		destination.Experience = snapshot.Experience;
		destination.SkillPoints = snapshot.SkillPoints;
		destination.Skills = snapshot.Skills;
		destination.Weapons = snapshot.Weapons;
		destination.Parts = snapshot.Parts;
		destination.SetPieces = snapshot.SetPieces;
		destination.Loot = snapshot.Loot;
		destination.EquippedWeapons = snapshot.EquippedWeapons;
		destination.EquippedGambits = snapshot.EquippedGambits;
	}

	public void ExportMilestones(Dictionary<string, ModeMilestoneSaveData> destination)
	{
		destination.Clear();
		foreach ((ProgressionSource source, ModeMilestoneSaveData milestone) in _milestones)
			destination[source.ToString()] = milestone;
	}

	private static bool TryAcquire(
		Dictionary<string, int> inventory,
		string id,
		int quantity)
	{
		if (string.IsNullOrWhiteSpace(id) || quantity <= 0)
			throw new ArgumentException("Inventory acquisition is invalid.");
		inventory.TryGetValue(id, out int previous);
		inventory[id] = checked(previous + quantity);
		return true;
	}

	private static void Validate(PlayerProfileSaveData data)
	{
		if (data.Level <= 0 || data.Experience < 0 || data.SkillPoints < 0)
			throw new InvalidOperationException("Saved player profile is invalid.");
		if (data.Skills is null || data.Weapons is null || data.Parts is null ||
			data.SetPieces is null || data.Loot is null ||
			data.EquippedWeapons is null || data.EquippedGambits is null)
			throw new InvalidOperationException("Saved player profile inventory is invalid.");
	}
}
