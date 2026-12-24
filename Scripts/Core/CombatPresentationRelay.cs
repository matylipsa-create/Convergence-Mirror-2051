using System;
using Godot;

namespace ConquerOfDarkness;

public partial class CombatPresentationRelay : Node
{
	private const double SlowTickSeconds = 0.1;
	private const int DeathQueueCapacity = 32;

	private readonly PendingDeath[] _deathQueue = new PendingDeath[DeathQueueCapacity];
	private Orchestrator? _orchestrator;
	private Timer? _slowTick;
	private uint _lastPublishedStateWord;
	private int _queueHead;
	private int _queueCount;
	private bool _hasPublishedStateWord;

	public override void _Ready()
	{
		_orchestrator = GetParent() as Orchestrator
			?? throw new InvalidOperationException("CombatPresentationRelay must be a child of Orchestrator.");

		_slowTick = new Timer
		{
			WaitTime = SlowTickSeconds,
			OneShot = false
		};
		_slowTick.Timeout += OnSlowTick;
		AddChild(_slowTick);
		_slowTick.Start();
	}

	public override void _ExitTree()
	{
		if (_slowTick is not null && GodotObject.IsInstanceValid(_slowTick))
			_slowTick.Timeout -= OnSlowTick;
	}

	public bool TryEnqueueDeath(
		ushort actorId,
		ushort killerId,
		bool isLastHit,
		byte waveIdx,
		bool isBoss)
	{
		if (_queueCount == _deathQueue.Length)
			return false;

		int tail = (_queueHead + _queueCount) % _deathQueue.Length;
		_deathQueue[tail] = new PendingDeath(actorId, killerId, isLastHit, waveIdx, isBoss);
		_queueCount++;
		return true;
	}

	private void OnSlowTick()
	{
		Orchestrator orchestrator = _orchestrator
			?? throw new InvalidOperationException("CombatPresentationRelay lost its Orchestrator.");
		uint stateWord = orchestrator.StateWord;
		if (!_hasPublishedStateWord || stateWord != _lastPublishedStateWord)
		{
			_lastPublishedStateWord = stateWord;
			_hasPublishedStateWord = true;
			orchestrator.PublishPresentationStateWord(stateWord);
		}

		int queuedAtTickStart = _queueCount;
		for (int index = 0; index < queuedAtTickStart; index++)
		{
			PendingDeath death = _deathQueue[_queueHead];
			_deathQueue[_queueHead] = default;
			_queueHead = (_queueHead + 1) % _deathQueue.Length;
			_queueCount--;

			orchestrator.PublishCombatDeath(
				death.ActorId,
				death.KillerId,
				death.IsLastHit,
				death.WaveIdx);
			if (death.IsBoss && death.IsLastHit)
			{
				orchestrator.PublishBossKillAward(
					death.ActorId,
					death.KillerId,
					death.WaveIdx);
			}
		}
	}

	private readonly record struct PendingDeath(
		ushort ActorId,
		ushort KillerId,
		bool IsLastHit,
		byte WaveIdx,
		bool IsBoss);
}
