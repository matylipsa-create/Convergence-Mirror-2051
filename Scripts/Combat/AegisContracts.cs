using System;
using System.Collections.Generic;

namespace Convergence.Combat;

public enum AegisControlMode
{
	Sidekick,
	DirectControl,
	PlayerFusion
}

public readonly record struct AegisTacticalContext(
	float PilotHealthRatio,
	float EnemyDensity,
	float ThreatDistance,
	bool PilotUnderAttack,
	bool FrameAtRisk);

public readonly record struct AegisTalkback(
	string Category,
	string Message,
	string GambitId);

public sealed class AegisContract
{
	private readonly HashSet<string> _equippedGambits =
		new(StringComparer.OrdinalIgnoreCase);

	public AegisControlMode ControlMode { get; private set; } =
		AegisControlMode.Sidekick;

	public IReadOnlyCollection<string> EquippedGambits => _equippedGambits;

	public bool SetControlMode(AegisControlMode mode)
	{
		if (!Enum.IsDefined(mode))
			throw new ArgumentOutOfRangeException(nameof(mode));
		ControlMode = mode;
		return true;
	}

	public bool EquipGambit(string gambitId)
	{
		if (string.IsNullOrWhiteSpace(gambitId))
			throw new ArgumentException("Gambit ID is required.", nameof(gambitId));
		return _equippedGambits.Add(gambitId);
	}

	public bool UnequipGambit(string gambitId) =>
		!string.IsNullOrWhiteSpace(gambitId) && _equippedGambits.Remove(gambitId);

	public string Evaluate(in AegisTacticalContext context)
	{
		if (context.PilotHealthRatio < 0.3f)
			return "aegis:defend_pilot";
		if (context.FrameAtRisk)
			return "aegis:regroup";
		if (context.PilotUnderAttack && context.ThreatDistance <= 12.0f)
			return "aegis:engage_threat";
		if (context.EnemyDensity <= 0.15f)
			return "aegis:hold_position";
		return "aegis:follow_pilot";
	}

	public AegisTalkback CreateTalkback(string gambitId)
	{
		if (string.IsNullOrWhiteSpace(gambitId))
			throw new ArgumentException("Gambit ID is required.", nameof(gambitId));
		string category = ControlMode == AegisControlMode.PlayerFusion
			? "fusion"
			: ControlMode == AegisControlMode.DirectControl
				? "command"
				: "sidekick";
		return new AegisTalkback(category, $"AEGIS responde: {gambitId}", gambitId);
	}
}
