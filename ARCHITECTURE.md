# Can You Survive — Technical Architecture

## 1. Engine and runtime stack

The project targets Godot 4.7 with C# under .NET 8. The runtime is centered around a modular orchestration layer designed to keep memory usage low and avoid loading unnecessary gameplay systems into memory while a different game state is active.

## 2. High-level modular model

The game is logically divided into four primary blocks:

### Campamento
The camp acts as the safe hub between mission loops. It manages training, workshop upgrades, civilian recruitment, trust overview, and base inventory. The camp should be activated on demand and unloaded when entering a mission or arena instance.

### Campaña
The campaign layer controls the strategic map and tactical progression. It handles enforcement of mission flow, insertion planning, and the state bridge between mission progression and the battle scene.

### Horda
The horde layer isolates enemy waves, predator behavior, and combat tension. It actively uses the in-battle crafting system and tracks difficulty modifiers and world pressure. It is intentionally separated from the base camp logic.

### Arena PvPvE
The arena is a live tactical combat layer for objective-based encounters. Its systems are isolated from narrative and camp logic so that the arena can run with a leaner memory footprint.

## 3. Lazy-loading execution model

The lazy-loading stack is built around the following runtime components:

- `SubsystemLoader`: loads and unloads modules and resource manifests in a controlled way.
- `SubsystemStateManager`: tracks the lifecycle state of each module.
- `SubsystemTransitionManager`: handles safe state transitions between modules.

The expected lifecycle is:

```text
Inactive -> Loading -> Active -> Unloading -> Inactive
```

The transition manager is responsible for sequencing the old module shutdown, scene unloading, and the activation of the next module without creating overlapping state.

This is essential for maintaining responsiveness across the camp, campaign, horde, and arena boundaries.

## 4. Loader and subsystem flow

The runtime uses a practical event-driven flow:

1. A module request is issued by the campaign or mode controller.
2. The loader resolves the manifest or scene path.
3. The target subsystem enters `Loading`.
4. The previous active module is torn down using `QueueFree()` and reference cleanup.
5. The new subsystem becomes `Active`.
6. Runtime telemetry is exported as a snapshot for diagnostics.

This ensures the active gameplay state remains as compact as possible.

## 5. Persistence and JSON bridge pipeline

The project uses a multi-bridge serialization model for state continuity. The key concept is that mission, faction, and NG+ progression data are moved through separate bridge channels rather than being embedded into a single monolithic save file.

### Bridge responsibilities

1. Mission state bridge
   - mission id
   - current objective data
   - world region
   - threat and progression state

2. Shelter / camp bridge
   - workshop inventory
   - salvaged gear
   - resource conversion state
   - camp upgrades and training data

3. Faction / social bridge
   - trust deltas
   - fear and opportunism values
   - political climate and local consequences

4. NG+ / progression bridge
   - shop upgrades
   - difficulty scaling modifiers
   - persistent meta progression

The `UnifiedCampaignPipeline.cs` layer validates metadata such as schema version and bridge name before applying runtime data. This guards against malformed or stale save files entering the active game state.

## 6. State validity and safe persistence

The project includes defensive save handling:

- parent directories are created before writing to `user://`
- save paths are normalized
- empty or invalid payloads are rejected
- schema metadata is checked for compatibility

This keeps the runtime resilient when custom save paths or NG+ transitions are involved.

## 7. Horizon Effect and atmosphere layer

The `HorizonAtmosphereController.cs` implements the Horizon Effect, which modulates the visual tone of the world as the breach pressure intensifies.

### Core behavior

- ambient energy changes with breach state
- color tint shifts toward increasingly unstable spectral tones
- fog density and exposure scale with tension
- distortion and atmosphere blend smoothly over time
- background and post-process settings are driven by a finite profile state machine

### States

- `Stable`
- `FractureWarning`
- `BreachDrift`
- `Catastrophic`

The atmosphere controller reads from runtime tension, campaign state, and current breach distance to continuously interpolate toward the correct visual profile.

## 8. Procedural radio and narrative flow

The `RadioCodecManager` exposes a lightweight procedural codec pipeline for dynamic briefing updates. It allows the game to queue messages and trigger route changes without blocking the main gameplay loop.

### Main use cases

- tactical route update
- mission briefing objective change
- runtime alert broadcast
- faction movement and crisis signal

This provides a MGS-style tactical communication layer for a world that evolves in response to campaign tension and mission state.

## 9. Civilian recruitment and camp training

The `CampRecruitmentAndTrainingDirector` manages the civilian pool and training progression for camp units. This connects the base camp to strategic progression, because points earned through missions can feed into stronger and more specialized camp support roles.

Potential training tracks:

- Scout
- WorkshopEngineer
- HordeDefender

This keeps the camp useful beyond a simple resource hub and adds meaningful long-term progression.

## 10. Regional mutators and social consequences

The `RegionalMutatorRegistry` maps real-world regional contexts to environmental mutation profiles. Regions can define:

- region name
- real-world location
- horizon distortion factor
- ambient audio track id

The `FactionConsequencesResolver` then converts trust, scarcity, and tension into political consequences. This is where faction pressure and destabilization become real gameplay factors rather than abstract UI values.

## 11. Audio and combat feedback systems

The audio and combat feedback layer is meant to make the game feel physically and emotionally heavy through the action loop.

### `DynamicAudioDirector`
- adapts music and bus volumes by intensity profile
- reacts to threat pressure and horde conditions
- lets the game mix industrial ambience, combat energy, and critical alarms without a hardcoded soundtrack override

### `CombatFeedbackController`
- adds recoil and impact-driven camera motion
- makes impact force visible through pulse/flash feedback
- improves tactile satisfaction for melee or ranged engagements

These systems are designed to support the more cinematic and oppressive tone of the project.

## 12. Runtime integration model

The runtime integrator is centered around the `Orchestrator` and `CampaignDirector`:

- the orchestrator owns the central runtime tension and event flow
- the campaign director owns campaign progression and mission state
- the narrative, social, and world subsystems are connected to the runtime and can be activated automatically when the game state demands it

This keeps critical systems centralized while still allowing modular subsystem development.

## 13. Build and validation

Run from the project root:

```bash
dotnet restore

dotnet build "ConquerOfDarkness.csproj" -nologo
```

This is the primary validation command for the current project structure and should remain the default quick verification command during all development iterations.

## 14. Recommended next workstreams

The architecture is ready for the next generation of immersion work:

- deeper scene-specific module manifests for Camp, Campaign, Horde, and Arena
- region-specific scene mutation and world ambience binding
- radio event triggers tied to actual mission and faction state changes
- expanded unit balancing and camp progression tuning
- save validation tests for multiple bridge payload combinations

## 15. Summary

The project is structured to evolve from a gameplay prototype into a high-end tactical survival experience without sacrificing modularity. The core idea is simple: only the active layer should be loaded, while all other systems remain dormant and safe until needed. That is the foundation that makes the wider GOTY vision feasible.
