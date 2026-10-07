using System.Collections.Generic;
using Godot;

namespace ConquerOfDarkness;

[GlobalClass]
public partial class P2PSquadHostAggregator : Node
{
	public const long HostPlayerId = 1;

	[Signal]
	public delegate void PlayerSquadChangedEventHandler(long playerId, StringName squadId);

	[Signal]
	public delegate void PlayerSquadUnregisteredEventHandler(long playerId, StringName squadId);

	[Signal]
	public delegate void SquadRegistrationRejectedEventHandler(
		long playerId, StringName squadId, string reason);

	[Signal]
	public delegate void SquadCountsChangedEventHandler(int playerCount, int squadCount);

	[Export(PropertyHint.Range, "1,16,1")]
	public int MaximumClients { get; set; } = 16;

	private readonly Dictionary<long, StringName> _playerSquads = new();

	public int PlayerCount => 1 + CountNonHostPlayers();
	public int SquadCount => CountDistinctSquads();
	public IReadOnlyDictionary<long, StringName> PlayerSquads => _playerSquads;

	public bool RegisterPlayerSquad(long playerId, StringName squadId)
	{
		if (playerId <= 0)
		{
			return Reject(playerId, squadId, "Player ID must be positive.");
		}

		if (string.IsNullOrWhiteSpace(squadId.ToString()))
		{
			return Reject(playerId, squadId, "Squad ID cannot be empty.");
		}

		int maximumPlayers = 1 + Mathf.Clamp(MaximumClients, 1, 16);
		if (!_playerSquads.ContainsKey(playerId) && PlayerCount >= maximumPlayers)
		{
			return Reject(playerId, squadId, "The host player limit has been reached.");
		}

		_playerSquads[playerId] = squadId;
		EmitSignal(SignalName.PlayerSquadChanged, playerId, squadId);
		EmitCountsChanged();
		return true;
	}

	public bool UnregisterPlayerSquad(long playerId)
	{
		if (!_playerSquads.TryGetValue(playerId, out StringName? squadId) || squadId is null)
		{
			return Reject(playerId, new StringName(), "Player has no registered squad.");
		}

		_playerSquads.Remove(playerId);
		EmitSignal(SignalName.PlayerSquadUnregistered, playerId, squadId);
		EmitCountsChanged();
		return true;
	}

	private int CountNonHostPlayers()
	{
		int count = 0;
		foreach (long playerId in _playerSquads.Keys)
		{
			if (playerId != HostPlayerId)
			{
				count++;
			}
		}

		return count;
	}

	private int CountDistinctSquads()
	{
		HashSet<StringName> squads = new();
		foreach (StringName squadId in _playerSquads.Values)
		{
			squads.Add(squadId);
		}

		return squads.Count;
	}

	private bool Reject(long playerId, StringName squadId, string reason)
	{
		EmitSignal(SignalName.SquadRegistrationRejected, playerId, squadId, reason);
		return false;
	}

	private void EmitCountsChanged()
	{
		EmitSignal(SignalName.SquadCountsChanged, PlayerCount, SquadCount);
	}
}