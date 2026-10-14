# Getting Started

This guide helps you set up and run Can You Survive on a local workstation using Godot 4.7 and .NET 8.

## Requirements

- Godot 4.7
- .NET 8 SDK
- Git
- A local checkout of this repository

## Clone the repository

```bash
git clone https://github.com/matylipsa-create/Can_You_Survive-.git
cd Can_You_Survive-
```

## Install dependencies and validate the project

From the repository root:

```bash
dotnet restore

dotnet build "ConquerOfDarkness.csproj" -nologo
```

If the build succeeds, the project is ready to open in Godot or to continue with runtime development.

## Open the project in Godot

1. Launch Godot 4.7.
2. Open the project folder.
3. Select the root `project.godot` file.
4. Let the editor load the scene tree and C# project.

## Preview the A.E.G.I.S. render setup

Open `Scenes/VisualTests/AegisCinematicLookdev.tscn` and run the current scene
(F6). This isolated 3D look-dev scene does not replace the game's configured
main menu. It includes placeholder mech/pilot/enemy geometry, a cel-shader with
an outline pass, cinematic lighting, fog, and a physical floor.

For the Jinete roster and Omnios placeholder lineup, open
`Scenes/VisualTests/JineteRosterLookdev.tscn` and run the current scene (F6).
The optional `Scenes/Enemies/JineteCaptainDirector.tscn` wires the existing
Jinete cycle events to the Nightmare, Reaper, Breeder, and Reverso scenes.

- `C`: alternate cinematic dialogue shots between A.E.G.I.S. and Reverso.
- `Escape`: return to the overview shot.
- `R`: trigger A.E.G.I.S.'s rampage protocol and pilot ejection sequence.
- `Q`: speak a Reverso line and advance Punto Cero by 25%; at 100% its
  telegraphed area attack can be observed in play mode.
- Hold `Space` while airborne to ignite the pilot's fuel-consuming jetpack.

Reverso's named attacks are `Aguja Carmesí` (a telegraphed ranged strike),
`Mordida del Eco` (close-range damage), and `Colapso de Punto Cero` (a
high-charge area attack). Run `Tests/ReversoCombatTestRunner.tscn` with F6 to
check attack identity, dialogue, charge clamping, and one-shot collapse signals.
Run `Tests/AIBossesTestRunner.tscn` with F6 to check captain damage contracts,
Breeder brood spawning, roster routing, and Omnios's four act transitions.

The placeholder meshes are for composition and shader checks only; replace
them with licensed production models and retune outline width, light placement,
and exposure before final renders.

## Recommended local workflow

- Keep the main gameplay loop in `Scripts/Core`.
- Use `Scripts/Systems` for in-combat systems and base loops.
- Keep the world, faction, and narrative logic isolated in their dedicated folders.
- Keep visual experiments in `Scenes/VisualTests` so the production entry scene
  remains unchanged.
- Use `dotnet build` after C# edits before testing in-editor.

## Typical validation flow

```bash
dotnet build "ConquerOfDarkness.csproj" -nologo
```

## Main project modules

- `CampaignDirector`: campaign progression and mission flow
- `Orchestrator`: global runtime tension and event integration
- `SubsystemLoader`: lazy loading and scene activation
- `SubsystemTransitionManager`: lifecycle state switching
- `HorizonAtmosphereController`: atmospheric breach visuals
- `DynamicAudioDirector`: industrial tension audio control
- `CombatFeedbackController`: recoil, hit pulse, and impact feedback
- `RadioCodecManager`: procedural radio and route changes

## Troubleshooting

### Build fails

- Confirm the .NET 8 SDK is installed.
- Run `dotnet restore` before building again.
- Check the project root for `ConquerOfDarkness.csproj`.

### Editor does not detect C# scripts

- Reopen the project in Godot after the SDK is installed.
- Make sure the project is opened from the repository root, not a subfolder.

## Next steps

- Review `README.md` for the full project overview.
- Review `ARCHITECTURE.md` for the technical runtime and persistence design.
- Continue by integrating the active scene flow, modules, and save pipeline for the next gameplay milestone.
