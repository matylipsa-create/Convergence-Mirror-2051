using Godot;
using Convergence.Core;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Convergence.Progression
{
    public enum PathType { None, White, Dark, Grey }
    public enum CoreType { None, WhiteCore, DarkCore, GreyCore }

    public partial class PathSystem : Node, ISynapseAgent
    {
        public string AgentName => "Path_System_Synapse";
        public AgentBias Bias => AgentBias.Gameplay;
        public bool IsActive { get; set; } = true;

        private const string PathProgressSavePath = "user://path_progress.json";
        private string _pathProgressJson = "{}";

        // Estado actual del jugador
        public PathType CurrentPath { get; private set; } = PathType.None;
        public List<CoreType> OwnedCores { get; private set; } = new List<CoreType>();

        // Pasivas heredadas del NG+ (las 5 skills)
        public List<string> InheritedPassives { get; private set; } = new List<string>();

        // Slots disponibles para el Core Spark (Base 4, -1 por herencia)
        public int MaxCoreSlots { get; private set; } = 4;

        public override void _Ready()
        {
            LoadPathProgress();
        }

        public void InitializeSynapse()
        {
            GD.Print($"[{AgentName}] Sistema de Sendas inicializado. Slots base: {MaxCoreSlots}");
            LoadPathProgress();
        }

        public void SynapseProcess(double delta, GlobalTelemetry telemetry) { }

        // Se llama al final del Acto III cuando el jugador sacrifica su Aegis
        public void SacrificeAegisAndInherit(PathType chosenPath, List<string> passives)
        {
            if (CurrentPath != PathType.None) return; // Ya eligió senda

            CurrentPath = chosenPath;
            InheritedPassives = passives;
            MaxCoreSlots--;

            if (chosenPath == PathType.White) OwnedCores.Add(CoreType.WhiteCore);
            if (chosenPath == PathType.Dark) OwnedCores.Add(CoreType.DarkCore);

            GD.Print($"[{AgentName}] Aegis sacrificado. Senda elegida: {CurrentPath}. Slots restantes: {MaxCoreSlots}");

            CheckGreyPathUnlock();
            SavePathProgress();
        }

        // Se llama al equipar un núcleo nuevo (por ejemplo, al encontrar uno)
        public void EquipCore(CoreType core)
        {
            if (OwnedCores.Contains(core)) return; // Ya lo tiene
            if (OwnedCores.Count >= MaxCoreSlots)
            {
                GD.Print($"[{AgentName}] No hay slots libres para equipar {core}");
                return;
            }

            OwnedCores.Add(core);
            GD.Print($"[{AgentName}] Núcleo equipado: {core}. Total: {OwnedCores.Count}/{MaxCoreSlots}");

            CheckGreyPathUnlock();
            SavePathProgress();
        }

        private void CheckGreyPathUnlock()
        {
            bool hasWhite = OwnedCores.Contains(CoreType.WhiteCore);
            bool hasDark = OwnedCores.Contains(CoreType.DarkCore);

            if (hasWhite && hasDark && CurrentPath != PathType.Grey)
            {
                CurrentPath = PathType.Grey;
                GD.Print($"[{AgentName}] ¡SENDA GRIS DESBLOQUEADA! Hibridación Blanca/Oscura activa.");
                // TODO: Desbloquear el Núcleo Gris universal para futuros NG+
            }
        }

        private void LoadPathProgress()
        {
            if (!Godot.FileAccess.FileExists(PathProgressSavePath))
            {
                ResetPathProgress();
                return;
            }

            using Godot.FileAccess file = Godot.FileAccess.Open(PathProgressSavePath, Godot.FileAccess.ModeFlags.Read)
                ?? throw new InvalidOperationException("Could not open saved path progress.");
            _pathProgressJson = file.GetAsText();

            try
            {
                PathProgressData data = JsonSerializer.Deserialize<PathProgressData>(_pathProgressJson) ?? new PathProgressData();
                CurrentPath = Enum.TryParse<PathType>(data.CurrentPath, out PathType parsed) ? parsed : PathType.None;
                OwnedCores.Clear();
                foreach (string core in data.OwnedCores)
                {
                    if (Enum.TryParse<CoreType>(core, out CoreType coreType))
                        OwnedCores.Add(coreType);
                }
                InheritedPassives = data.InheritedPassives ?? new List<string>();
            }
            catch (Exception error) when (error is JsonException or InvalidOperationException)
            {
                GD.PushWarning($"[Path_System] Could not parse saved path progress: {error.Message}");
                ResetPathProgress();
            }
        }

        private void SavePathProgress()
        {
            PathProgressData data = new PathProgressData
            {
                CurrentPath = CurrentPath.ToString(),
                OwnedCores = OwnedCores.Select(core => core.ToString()).ToList(),
                InheritedPassives = InheritedPassives
            };
            _pathProgressJson = JsonSerializer.Serialize(data);

            using Godot.FileAccess file = Godot.FileAccess.Open(PathProgressSavePath, Godot.FileAccess.ModeFlags.Write)
                ?? throw new InvalidOperationException($"Could not save path progress: {Godot.FileAccess.GetOpenError()}.");
            file.StoreString(_pathProgressJson);
        }

        private void ResetPathProgress()
        {
            CurrentPath = PathType.None;
            OwnedCores.Clear();
            InheritedPassives.Clear();
            _pathProgressJson = "{}";
        }

        public void ShutdownSynapse() { }

        private sealed class PathProgressData
        {
            public string CurrentPath { get; set; } = "None";
            public List<string> OwnedCores { get; set; } = new List<string>();
            public List<string> InheritedPassives { get; set; } = new List<string>();
        }
    }
}
