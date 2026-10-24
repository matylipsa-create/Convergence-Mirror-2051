# CONVERGENCE: MIRROR 2051

> "No somos máquinas. Somos evolución."

<p align="center">
  <img src="Arts/StoreImages/logo.png" alt="Convergence: Mirror 2051 logo" width="980" />
</p>

## 🎯 Pitch Público

Un ARPG de mechas que fusiona la velocidad de Titanfall, el peso de Hawken y el terror de Left 4 Dead. Pilota un AEGIS de 6 metros, cierra la brecha temporal y sobrevive al Velo mientras la realidad se desmorona a tu alrededor.

## ✨ Features

- ⚔️ **Combate Híbrido:** Souls-like Parry + Devil May Cry combos, ritmo agresivo y lectura de ataque.
- 🤖 **Evolución de Mechas:** 14 chasis AEGIS desde Prime hasta Unleashed y Omni.
- 🌌 **Terror Cósmico:** hordas adaptativas por tiempo, oscuridad dinámica y enemigos que interfieren tu HUD.
- 🧠 **Syneris AI:** un cerebro neuronal que lee tus acciones y ajusta la dificultad y la presión del mundo.
- 🌐 **Multijugador P2P:** coliseo, clanes, reputación (Saints / Sinners / Conquerors) y loot mítico.

## 🧭 El ADN del juego

Convergence: Mirror 2051 es un proyecto de acción y supervivencia con identidad propia: mezcla movilidad vertical, peso de mecha, combate táctico, horror ambiental y progresión de campaña. El jugador vive una paradoja temporal en un planeta fragmentado por brechas dimensionales, mutaciones biomecánicas y enemigos nacidos de la corrupción del Velo.

### Gameplay Loop

- **Exploración de brecha:** despliegue táctico, rutas peligrosas y zonas con alteración del tiempo.
- **Combate de alta presión:** parry, evasión, daño por sincronía y flujo de combate.
- **Mutación y evolución:** activación de poderes, cambios de estilo y potenciación de chasis.
- **Supervivencia y amenaza:** hordas, eventos caóticos y progresión en ambientes hostiles.
- **Campaña y progresión:** decisiones, riesgo, recompensas permanentes y crecimiento del Operador.

## 🖼️ Screenshots / Key Moments

Próximamente: Gameplay Footage

<p align="center">
  <img src="Arts/StoreImages/icon.png" alt="Convergence: Mirror 2051 icon" width="200" />
  <img src="Assets/godotnaut_0.png" alt="Concept art / gameplay placeholder" width="420" />
</p>

> El proyecto ya incluye activos visuales reutilizables para presentación pública, branding y contenido de showcase.

## 🧱 Arquitectura del Proyecto

El juego está pensado como una base modular y escalable, orientada a mantenimiento, testing y crecimiento del contenido.

### Sistema central

- `Scripts/Core/Orchestrator.cs` — orquestación global del flujo de juego.
- `Scripts/Core/CampaignDirector.cs` — lógica de campaña y progresión.
- `Scripts/Core/EventBus.cs` — comunicación desacoplada entre sistemas.
- `Scripts/Core/SubsystemLoader.cs` — carga activa de módulos.
- `Scripts/Core/SubsystemStateManager.cs` — gestión de estado de subprocesos y sistemas.
- `Scripts/Core/SubsystemTransitionManager.cs` — transición entre estados funcionales.
- `Scripts/Core/Persistence/SaveManager.cs` — persistencia del progreso.

### Sistemas complementarios

- `Scripts/AI` — IA, memory, squad logic y gambits.
- `Scripts/Combat` — daño, armas, feedback visual y combate.
- `Scripts/Progression` — mutaciones, ventajas y evolución del jugador.
- `Scripts/Modes` — Horde, PvPvE, campaña y arquetipos de modo.
- `Scripts/Visuals` — estilo visual, shaders, cámaras y performance.
- `Scripts/World` — biomas, mutadores regionales y entorno dimensional.

## 🛠️ Stack Técnico

- **Motor:** Godot 4.7.2
- **Lenguaje principal:** C#
- **SDK:** .NET 8
- **Formato principal:** Godot Mono / .NET runtime
- **Proyecto base:** `ConquerOfDarkness.csproj`

## 📁 Estructura de carpetas

```text
Convergence-Mirror-2051/
├── Arts/
├── Assets/
├── Content/
├── Data/
├── Map/
├── PlayerCharacter/
├── Resources/
├── Scenes/
├── Scripts/
├── Shaders/
├── Tests/
├── ConquerOfDarkness.csproj
├── ConquerOfDarkness.sln
├── project.godot
├── README.md
├── GETTING_STARTED.md
├── ARCHITECTURE.md
└── SYNERIS_ARCHITECTURE.md
```

## 🚀 Estado actual

- **Fase:** Pre-Alpha / prototipo jugable
- **Enfoque:** gameplay, modularidad y escalabilidad técnica
- **Objetivo:** convertir la base del juego en una experiencia de alto impacto visual y de juego

## ✅ Resumen

Convergence: Mirror 2051 ya tiene una base sólida, con identidad visual, narrativa, estructura técnica y un enfoque de juego claro. Lo que más le falta para lucir como un proyecto de nivel Steam / Publisher es una presentación más limpia, visualmente poderosa y con un branding más consistente.

Este README apunta a eso: comunicar el proyecto con claridad, mostrar su tono épico y dejar la parte técnica ordenada para quienes entran al repositorio.

---

## REPORTAR
- ¿README actualizado con estilo Steam? [SÍ]
- ¿Banner y Features agregados? [SÍ]
