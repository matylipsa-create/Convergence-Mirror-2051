using System;
using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

public sealed record DimensionalBiomeProfile(
	StringName Id,
	string DisplayName,
	string Region,
	float RadiationHigh,
	float EntropyHigh);

[GlobalClass]
public partial class DimensionalBiomeRegistry : Node
{
	[Signal]
	public delegate void ProfileLookupCompletedEventHandler(StringName id, bool found);

	private readonly Dictionary<StringName, DimensionalBiomeProfile> _profiles = new()
	{
		[new StringName("jungla_jurasica")] = new(
			new StringName("jungla_jurasica"), "Jungla Jurásica", "Amazonas", 0.85f, 0.78f),
		[new StringName("silent_hill_inferno")] = new(
			new StringName("silent_hill_inferno"), "Silent Hill Infernal", "Silent Hill", 0.65f, 0.95f),
		[new StringName("cielo_espejo_paralelo")] = new(
			new StringName("cielo_espejo_paralelo"), "Cielo Espejo Paralelo", "Cielo Paralelo", 0.88f, 0.82f)
	};
	private static readonly Dictionary<StringName, StringName> ProfileAliases = new()
	{
		[new StringName("JurassicJungle")] = new StringName("jungla_jurasica"),
		[new StringName("SilentHillInferno")] = new StringName("silent_hill_inferno"),
		[new StringName("ParallelSkyMirror")] = new StringName("cielo_espejo_paralelo")
	};

	public bool TryGetProfile(StringName id, out DimensionalBiomeProfile? profile)
	{
		StringName canonicalId = ProfileAliases.TryGetValue(id, out StringName? alias) && alias is not null
			? alias
			: id;
		bool found = _profiles.TryGetValue(canonicalId, out profile);
		EmitSignal(SignalName.ProfileLookupCompleted, id, found);
		return found;
	}

	public DimensionalBiomeProfile GetProfileOrThrow(StringName id)
	{
		if (TryGetProfile(id, out DimensionalBiomeProfile? profile) && profile is not null)
		{
			return profile;
		}

		throw new KeyNotFoundException($"Unknown dimensional biome '{id}'.");
	}

	public int GenerateSeedFor(StringName id, int worldSeed = 0)
	{
		if (ProfileAliases.TryGetValue(id, out StringName? alias) && alias is not null)
		{
			id = alias;
		}

		uint hash = 2166136261;
		foreach (char character in id.ToString())
		{
			hash = (hash ^ character) * 16777619;
		}

		uint seed = unchecked((uint)worldSeed);
		for (int byteIndex = 0; byteIndex < sizeof(uint); byteIndex++)
		{
			hash = (hash ^ (byte)(seed >> (byteIndex * 8))) * 16777619;
		}

		return unchecked((int)hash);
	}
}