# Hybrid mutagen system

The mutagen system adds a second combat action to the existing player weapon:

- `fire` — left mouse button; keeps the existing weapon path.
- `cast_mutagen` — right mouse button; casts the selected mutagen.
- `cycle_mutagen` — `Q`; rotates through the five base mutagens in catalog order.

The player scene contains the weapon mount and the right-hand mutagen mount.
No weapon, syringe, particle texture, or character model asset is required by
the system.

## Runtime and progression

`MutagenSystem` is registered as `/root/MutagenSystem`. It starts each runtime
with 100 EVE, regenerates EVE at 2 per second, and emits `EveChanged` when the
resource changes. An `EveSyringe` Area3D restores its configured amount once
when a player enters it; it remains in the world if EVE is already full.

Each successful cast spends the mutagen's EVE cost, starts that mutagen's own
cooldown and effect timer, and grants one mastery XP. Mastery thresholds are
stored per mutagen in `mutagens_base.json`: 0, 100, 500, 1,000, and 5,000 XP
for levels 1 through 5. An amplifier stone adds its tier to the target
mutagen's mastery level and advances its XP to at least the new level's
threshold; it does not change a character level.

Data files:

- `Data/Progression/mutagens_base.json` — five effects and five level values
  per mutagen.
- `Data/Progression/sub_mutagens.json` — four sub-mutagen choices per base.
- `Data/Progression/amplifier_stones.json` — stone tier and drop chance data.

The catalog validates schema version, counts, parent/allowed-submutagen
relationships, mastery ordering, ids, costs, and stone ranges before runtime
use. `EquipSubMutagen(baseId, subId)` validates the parent relationship.
Progression is currently runtime-only; persistence was intentionally left
outside this phase rather than changing `SaveManager`.

## Effects and integration hooks

`MutagenEffectController` activates and removes effects from
`MutagenSystem` signals:

- Regeneration heals the player over time and exposes `NotifyAllyRevived` /
  `HealRevivedAlly` for revive systems using the Cauterization sub-mutagen.
- Strength multiplies weapon damage for its duration and adds a lightweight
  red, shadowless light.
- Speed multiplies movement speed and uses a small CPU particle trail.
- Perception reveals tagged invisible enemies, marks nearby enemies, and
  drives the existing Mantis HUD overlay.
- Anomaly damages nearby enemies and emits `AnomalyBreachRequested` with
  position, radius, damage, and duration. The signal is the integration point
  for the PortalSystem planned for Phase 15.9; this phase does not create
  portal visuals or movement/absorption physics.

Sub-mutagen definitions are data-driven and can be equipped per base mutagen.
Effects consume supported modifiers (including healing multiplier, reduced
Anomaly EVE cost, extra Anomaly portals, and EVE from affected enemies);
remaining modifier values are available in the catalog for the relevant
systems to adopt without changing the schema.

Successful casts also notify `MusicDirector` (short mood transition) and
`FourthWallSystem` (heartbeat/haptic feedback). The HUD displays current EVE,
selected mutagen, mastery level, and a radial cooldown indicator.

## Validation

Run:

```text
dotnet build ConquerOfDarkness.csproj
godot --headless --path . res://Tests/MutagenSystemTestRunner.tscn
```

The test scene covers EVE spending/refills/regeneration, cast XP and the
100-use mastery threshold, simultaneous weapon and mutagen input, amplifier
stones, cycling, all five mutagens and their effects, and the music/heartbeat
hooks.

Headless FPS and render monitors do not represent the target Intel HD machine.
Use the interactive main scene to measure actual Compatibility-renderer
performance; no 120-FPS hardware claim is made from headless results. The test
runner prints FPS and render-buffer metrics with an explicit headless-only
warning so unavailable GPU measurements are not mistaken for zero usage.
