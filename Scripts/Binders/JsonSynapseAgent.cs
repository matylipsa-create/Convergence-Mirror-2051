using System;
using System.Threading;
using System.Threading.Tasks;
using Convergence.Core;
using Godot;
using Sinerys.Core.Persistence;

namespace Convergence.Binders;

public partial class JsonSynapseAgent : Node, ISynapseAgent
{
	private SaveManager? _saveManager;
	private int _isSaving;

	public string AgentName => "Json_Persistence_Synapse";
	public AgentBias Bias => AgentBias.Performance;
	public bool IsActive { get; set; } = true;
	public bool IsSaving => Volatile.Read(ref _isSaving) != 0;

	public void InitializeSynapse()
	{
		_saveManager = GetTree().Root.GetNodeOrNull<SaveManager>("SaveManager")
			?? throw new InvalidOperationException("The SaveManager autoload is unavailable.");
		GD.Print($"[{AgentName}] Inicializado. Persistencia asíncrona lista.");
	}

	public void SynapseProcess(double delta, GlobalTelemetry telemetry)
	{
	}

	public async Task<bool> SaveAsync(int slot = 1)
	{
		if (!IsActive || Interlocked.CompareExchange(ref _isSaving, 1, 0) != 0)
		{
			return false;
		}

		try
		{
			SaveManager saveManager = _saveManager
				?? throw new InvalidOperationException("The persistence agent is not initialized.");
			bool saved = await saveManager.SaveGameAsync(slot);
			if (saved)
			{
				GD.Print($"[{AgentName}] Partida guardada en el slot {slot}.");
			}

			return saved;
		}
		finally
		{
			Interlocked.Exchange(ref _isSaving, 0);
		}
	}

	public void ShutdownSynapse()
	{
		_saveManager = null;
	}
}
