using System;
using Godot;

namespace Convergence.Modes.Horde;

public readonly record struct HordeWavePlan(
	int Wave,
	int TargetActiveEnemies,
	string ArenaId,
	bool WorldBossEligible,
	int SendaIndex);

public sealed class HordeCampaignDirector
{
	public const int ActiveEnemyTarget = 50;
	public const int ArenaRotationEveryWaves = 4;
	public const int CampaignSendas = 7;

	private static readonly string[] Arenas =
	{
		"bosque_ciego",
		"costa_hundida",
		"ciudad_ceniza",
		"giza_ionizada"
	};

	public string GetArenaId(int wave)
	{
		if (wave <= 0)
			throw new ArgumentOutOfRangeException(nameof(wave));
		int index = ((wave - 1) / ArenaRotationEveryWaves) % Arenas.Length;
		return Arenas[index];
	}

	public HordeWavePlan BuildPlan(int wave)
	{
		if (wave <= 0)
			throw new ArgumentOutOfRangeException(nameof(wave));
		int pressure = wave >= 4 ? wave / 4 : 0;
		int target = Mathf.Clamp(ActiveEnemyTarget + pressure * 5, ActiveEnemyTarget, 75);
		return new HordeWavePlan(
			wave,
			target,
			GetArenaId(wave),
			wave % 20 == 0,
			GetSendaIndex(wave));
	}

	public int GetSendaIndex(int wave)
	{
		if (wave <= 0)
			throw new ArgumentOutOfRangeException(nameof(wave));
		return 1 + ((wave - 1) / 7) % CampaignSendas;
	}
}
