# Can You Survive

Can You Survive is a Godot 4.7 / .NET 8 survival-action prototype built around a modular runtime architecture for a post-CERN global campaign. The project blends tactical campaign progression, horde defense, base management, faction trust, procedural radio briefs, and atmospheric world mutation into a single gameplay framework.

## Engine and toolchain

- Godot: 4.7
- .NET: 8.0
- Language: C#
- Project file: `ConquerOfDarkness.csproj`
- Renderer: Godot Compatibility (OpenGL), selected to preserve broad hardware support.

## Core design pillars

The project is built around a modular, low-memory runtime that loads only the active gameplay layer when needed:

- Campamento / Shelter
- Campaña global / Tactical map
- Modo Horda / Wave defense
- Arena PvPvE

This approach prevents unnecessary scene and system loading from bloating memory during transitions and keeps the game responsive across mission boundaries.

## Main architecture systems

- `CampaignDirector.cs`: orchestrates campaign progression, missions, resource flow, and major state publication.
- `Orchestrator.cs`: central runtime authority for tension, events, and runtime subsystem wiring.
- `SubsystemLoader.cs`: lazy-load logic for subsystem activation and resource preparation.
- `SubsystemStateManager.cs`: lifecycle tracking for `Inactive`, `Loading`, `Active`, `Unloading`, and `Failed` states.
- `SubsystemTransitionManager.cs`: async transition state machine for switching between active modules.
- `UnifiedCampaignPipeline.cs`: save and bridge serialization layer for campaign state and NG+ progression.
- `HorizonAtmosphereController.cs`: visual mutation and breach atmosphere controller.
- `DynamicAudioDirector.cs`: industrial audio intensity control for tense and horde combat states.
- `CombatFeedbackController.cs`: visual impact, recoil, and hit-pulse feedback layer.
- `RadioCodecManager.cs`: procedural radio and route updates.
- `CampRecruitmentAndTrainingDirector.cs`: camp civilian recruitment and unit training logic.
- `DnaBiasEvaluator.cs`: applies population DNA biases to operator combat, survival, and visual stats.
- `RegionalMutatorRegistry.cs`: world-region real-world mapping with distortion and audio tags.
- `FactionConsequencesResolver.cs`: local trust and geopolitical consequence resolution.
- `AdaptiveGraphicsManager.cs`: adapter-class-based quality ceiling and runtime frame-time scaling.

## Persistence

### SaveManager (slots)

- Autoload storing slot saves at `user://savegame_slot_N.json`.
- Uses `GameSaveData`, `SaveSchema`, and `SaveChecksum`.
- API: `SaveGameAsync(slot)` and `LoadGameAsync(slot)`.

### Separate persistence stores

| System | Path | Data |
| --- | --- | --- |
| `GlobalManager` | `user://horde_progress.json` | Horde progress |
| `GlobalManager` | `user://permanent_boss_rewards.json` | Permanent boss rewards |
| `CampaignDirector` | `user://campaign_state.json` | Campaign state |
| `PlayerProgressStore` | `user://player_progress.json` | `PlayerProgressData` |

`PlayerProgressStore` is separate from the slot-based `SaveManager`. It validates
JSON through `PlayerProgressData.TryDeserialize()` and reports invalid data to
Godot's error log and the EventBus when available. The reference schema is
`Data/Configs/player_progress_schema_v1.json`; run its checks with
`Tests/PlayerProgressStoreTestRunner.tscn`.

## Project structure

```text
CanYouSurvive/
├── Scripts/
│   ├── Audio/
│   ├── Campaign/
│   ├── Combat/
│   ├── Core/
│   ├── Data/
│   ├── Enemies/
│   ├── Entities/
│   ├── Genetics/
│   ├── Narrative/
│   ├── Networking/
│   ├── Player/
│   ├── Social/
│   ├── Spawning/
│   ├── Systems/
│   ├── UI/
│   ├── Visuals/
│   └── World/
├── Tests/
├── Scenes/
├── Assets/
├── Content/
├── ConquerOfDarkness.csproj
├── ConquerOfDarkness.sln
├── project.godot
├── README.md
├── ARCHITECTURE.md
├── SYNERIS_ARCHITECTURE.md
└── ART_PIPELINE.md
```

## Quick start

For step-by-step local setup, see [GETTING_STARTED.md](./GETTING_STARTED.md).

1. Open the project in Godot 4.7.
2. Ensure the .NET 8 SDK is installed.
3. Build the C# project before running or exporting.
4. Use the project scene and runtime autoloads to initialize the main orchestration flow.

## DNA biases

`Data/NPCs/npc_population_database.json` stores operator and civilian records, snake-case DNA
profiles, mental stability, and render parameters. `npc_types.json` remains supported as a legacy
population source. The player uses the configurable `npc_opt_rattrap` profile by default.
Mitochondrial Optimization enables passive healing at 1% of maximum health per second outside a
breach. Spontaneous Cell Mutation reduces maximum health progressively below 30% mental stability,
up to 15% at zero stability.

## Master data catalogs

Opening the campaign map loads the aberration catalog, the East Asia continent and timed sub-breach
schedule, the population catalog, and the world-state ledger through `DataMasterLoader`. The
continent loader validates elite spawn references against aberrations and filters expired or
resolved sub-breaches using UTC timestamps. Shelter production purchases and sub-breach collapse
outcomes are persisted atomically to `user://world_state_ledger.json`; the JSON under `Data/Save`
is the initial state template.

## Player controls

- `W`, `A`, `S`, `D`: move; `W` advances in the direction the player faces.
- `Space`: jump; `Ctrl`: crouch.
- `V`: cycle first-person, over-the-shoulder third-person, and isometric cameras.
- `C`: toggle the tactical/isometric camera.
- `Q`: cycle the selected mutagen; right mouse button: cast it.
- Left mouse button: fire; `Escape`: release or recapture the mouse.

## Mutagen visuals

The mutagen HUD and EVE resource remain driven by the existing five-mutagen
system. In third-person views, the player prototype capsule uses a procedural
shader for EVE-depletion veins and strength-mutagen hypertrophy; first-person
view hides that body mesh. Screen grading is event-driven by crisis tension
and EVE depletion. A level-five mutagen activation triggers a short ultimate
burst; this is a visual cue for maximum mastery, not a separate gameplay
ultimate ability. Mutagen visuals keep the selected global style mode and do
not modify the point-line renderer or its unified shader.

## Shelter camp and vehicle arcade

The main menu opens either the campaign map or the isometric Shelter Camp. Its
Shelter, Administration, R&D, and Hangar modules reuse the existing squad,
campaign, and progression systems. Camp structures are built from the shared
point-line data and unified renderer.

The Hangar loads four validated chassis from `Data/Vehicles`: land, amphibious,
hover, and interdimensional, with a point-line outlined hangar preview. Paint,
decals, and compatible installed modules are carried into the arcade run. WASD moves, the left mouse button fires, `E`
boosts, `Shift` dashes, and `Q` changes hover polarity. The 60-second route has
three nodes, pooled targets/projectiles/pickups, streak-based score multipliers,
and Scrap rewards. HUD text refreshes on state changes; the remaining time is a
progress bar, avoiding formatted countdown strings in the arcade frame loop.

Run the vehicle data and scoring checks in Godot with:

```bash
godot --headless --path . res://Tests/VehicleSystemTestRunner.tscn
```

Run the foundation event bus, progress serialization, and lore checks with:

```bash
godot --headless --path . res://Tests/FoundationTestRunner.tscn
```

Run the Horde and PvPvE EventBus integration checks with:

```bash
godot --headless --path . res://Tests/GameModesIntegrationTestRunner.tscn
```

## Build commands

From the project root:

```bash
dotnet restore

dotnet build "ConquerOfDarkness.csproj" -nologo
```

For a clean rebuild:

```bash
dotnet clean "ConquerOfDarkness.csproj"
dotnet build "ConquerOfDarkness.csproj" -nologo
```

## Gameplay loop summary

### Campamento
- base management
- salvage and upgrades
- civilian recruitment
- trust and political state review

### Campaña
- mission progression and node-based route selection
- field insertion logic
- JSON bridge and save continuity

### Horda
- pressure-based enemy spawning
- predator AI and defensive pacing
- real-time tension and audio escalation

### Arena PvPvE
- squad synergy and tactical extraction
- arena-style objective flow
- modular runtime isolation from campaign systems

## AI behavior framework

The 19 enemy catalog entries select one of five reusable movement profiles in `Data/Enemies/movement_profiles.json`. Profile speeds are authored in centimeters per second and converted to Godot units per second when applied. Profiles can be changed at runtime through `MovementComponent.SetProfile`; aberrant speed and turn-rate ranges are rolled when a profile is applied.

Gambit decisions use scores from 1 to 10, per-NPC cooldowns, a 0.5-second evaluation gate, and a 100-entry decision log. The `Node`-based Gambit API resolves a child `MemoryComponent` automatically; string-ID callers can supply one in `GambitContext`. Executors accept a `GambitExecutorContext`; `GambitExecutorRouter` can route actions to registered executors. Cover, healing, grenades, threat prioritization, and ally defense have behavior implementations. VIP protection and sabotage intentionally remain TODO stubs; StarGate's second phase currently publishes a close-request metadata flag until a world gate interaction API is available.

`MemoryComponent` keeps the newest 20 NPC events and adjusts action utility scores with a short decay. `SquadController` assigns cover, peek/lean, flank, and retreat targets through NavigationAgent3D where available and publishes movement metadata for actor controllers.

## Persistence and bridge model

The save/state architecture uses a multi-bridge JSON pipeline to move structured state between modules and stages of the game. A persisted campaign file should carry enough data to restore the active region, mission state, inventory, faction trust, and NG+ upgrades without breaking continuity.

## Graphics and hardware scaling

`AdaptiveGraphicsManager` starts in automatic mode. It uses Godot's video-adapter type as a conservative quality ceiling (discrete GPU: High, integrated GPU: Balanced, virtual/software GPU: Low), then adjusts one tier at a time using sustained frame-processing time and reported FPS. Three slow samples lower quality; ten consistently fast samples can restore quality, never above the detected ceiling. The automatic changes are limited to 3D render scale, 3D MSAA, the positional shadow atlas, and authored light shadows.

Godot 4.7 does not provide a portable API for total VRAM capacity. Adapter type is only a performance hint, not a VRAM-size reading; OpenGL Compatibility and headless runs can report `Other`. `Other`, empty, and unrecognized adapter types use a Low automatic ceiling so the game favors stability when the hardware class is unknown. The manager therefore does not claim to identify a 32 GB card or assume a VRAM budget. C# code can select a fixed `Low`, `Balanced`, or `High` mode with `GetNode<AdaptiveGraphicsManager>("/root/AdaptiveGraphics").SetQualityMode(GraphicsQualityMode.Balanced)`. The game retains the Compatibility renderer and does not switch rendering backends at runtime.

The engine-backed visual performance runner can be run with:

```powershell
& "C:\path\to\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --audio-driver Dummy --path . "res://Tests/PerformanceTest.tscn"
& "C:\path\to\Godot_v4.7.2-stable_mono_win64_console.exe" --headless --audio-driver Dummy --path . "res://Tests/GraphicsQualityTestRunner.tscn"
```

The performance runner uses a 120 FPS frame budget of 8.333 ms. It reports p95
elapsed frame time, p95 engine processing time, managed allocations and heap
size, and process working set. Headless runs can validate the engine-processing
budget, but do not validate rendered frame pacing or GPU performance; run the
same scene without `--headless` on the target device for those measurements.
The memory values describe the benchmark process and are measurements, not a
guarantee that the complete game fits within a particular system RAM budget.

## Notes

This project is under active runtime architecture development. The systems are intentionally designed to be modular, testable, and load-on-demand so that the game can scale from a compact prototype into a broader cinematic post-collapse survival experience.
