using Godot;
using Convergence.Core;
using System.Collections.Generic;

namespace Convergence.Progression
{
    public enum PathType { None, White, Dark, Grey }
    public enum CoreType { None, WhiteCore, DarkCore, GreyCore }

    public partial class PathSystem : Node, ISynapseAgent
    {
        public string AgentName => "Path_System_Synapse";
        public AgentBias Bias => AgentBias.Gameplay;
        public bool IsActive { get; set; } = true;

        // Estado actual del jugador
        public PathType CurrentPath { get; private set; } = PathType.None;
        public List<CoreType> OwnedCores { get; private set; } = new List<CoreType>();

        // Pasivas heredadas del NG+ (las 5 skills)
        public List<string> InheritedPassives { get; private set; } = new List<string>();

        // Slots disponibles para el Core Spark (Base 4, -1 por herencia)
        public int MaxCoreSlots { get; private set; } = 4;

        public void InitializeSynapse()
        {
            GD.Print($"[{AgentName}] Sistema de Sendas inicializado. Slots base: {MaxCoreSlots}");
            // Aquí cargaríamos el estado del PlayerProfile.json
        }

        public void SynapseProcess(double delta, GlobalTelemetry telemetry) { }

        // Se llama al final del Acto III cuando el jugador sacrifica su Aegis
        public void SacrificeAegisAndInherit(PathType chosenPath, List<string> passives)
        {
            if (CurrentPath != PathType.None) return; // Ya eligió senda

            CurrentPath = chosenPath;
            InheritedPassives = passives;
            MaxCoreSlots--; // El núcleo heredado ocupa 1 slot

            if (chosenPath == PathType.White) OwnedCores.Add(CoreType.WhiteCore);
            if (chosenPath == PathType.Dark) OwnedCores.Add(CoreType.DarkCore);

            GD.Print($"[{AgentName}] Aegis sacrificado. Senda elegida: {CurrentPath}. Slots restantes: {MaxCoreSlots}");

            CheckGreyPathUnlock();
            // TODO: Guardar en PlayerProfile.json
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

        public void ShutdownSynapse() { }
    }
}