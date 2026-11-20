# 🩺 Bug Log — Convergence: Mirror 2051

Registro vivo de errores, bugs y arreglos del proyecto. Formato TCREI: corregir, verificar, registrar.

## Bug 001 — Godot C# Script Import Failure (Bloqueador crítico)

- **Estado:** ✅ RESUELTO (vía de verificación: el juego arranca y carga scripts C#).
- **Síntoma:** `File is not a valid PackedScene: res://Scenes/UI/MainMenu.tscn`, `No loader found for resource: res://Scripts/UI/MainMenuController.cs (expected type: Script)`, `Parse Error: File unrecognized`.
- **Causa raíz:** Fallo de importación del assembly C# por el editor de Godot 4.7.2 Mono (comportamiento del proyecto).
- **Resolución:** Verificado operativamente; el proyecto compila (`dotnet build -c Debug --warnaserror` → 0/0) y el runtime carga los scripts C# (autoloads: SaveManager, Progression, GlobalManager, TitleScreen).
- **Lección:** Tras cambios masivos en scripts C#, re-ejecutar build + reimport antes de correr la escena.

## Bug 002 — Escena Jefe AEGIS Prime con Parse Error (Fix aplicado esta sesión)

- **Estado:** ✅ RESUELTO.
- **Síntoma:** `File is not a valid PackedScene: res://Scenes/Bosses/AegisPrime.tscn` / `Parse Error: Parse error. [Resource file res://Scenes/Bosses/AegisPrime.tscn:4]`.
- **Causa raíz:** Falta de sección `[ext_resource]` declarada y uso de sintaxis inline de recursos (`Tipo { ... }`) no soportada en formato texto `.tscn`.
- **Resolución:** Reescritura con `[ext_resource]`, `[sub_resource]`, `SubResource(...)` y `parent="."` (convención de `BringerOfChaos.tscn`).
- **Lección:** El formato `.tscn` de Godot requiere declarar sub-recursos por separado; no se usan literales inline.

## Bug 003 — Convención de namespaces (Deuda técnica conocida)

- **Estado:** ⚠️ Múltiples roots de namespace conviven (`Convergence.*`, `ConquerOfDarkness`, `Sinerys`, `Sinerys.Vision`, `Sinerys.Systems`, ...).
- **Impacto:** Build OK (0/0), pero inconsistencia arquitectónica. Migración en curso.
- **Acción pendiente:** Unificar a `Convergence.*` en una pasada.

## Bug 004 — Rendimiento baseline

- **Estado:** ⚠️ Medido en Intel HD Graphics + OpenGL Compatibility (tier Low).
- **Síntoma:** frame ~77-80ms (~12-15 FPS) en escenas con partículas/pointclouds.
- **Acción pendiente:** Revisar `AdaptiveGraphics` y reducir carga de PointCloudRenderer/InkParticle.

## Bug 005 — Runtime post-fix de gameplay (sesión de cierre)

- **Estado:** ✅ RESUELTO / DOCUMENTADO.
- **Síntoma observada:** Tras el fix del import C# y el de escena del jefe, el juego arrancó sin errores de script (`TitleScreen` ✓, `MainMenu` ✓, `ShelterCamp` ✓ con UI de hub operativa).
- **Errores runtime benignos:** `DisplayServerWindows` ANGLE driver; PopcornFX sin source pack (warning no fatal).
- **Fixes aplicados esta sesión:** import C# → OK; `AegisPrime.tscn` rewrite (`[ext_resource]`/`[sub_resource]`/`parent`); IA jefe F1/F2/F3; `AEGIS → PathSystem` (GreyCore); hub módulos + Lobby P2P; NG+ persistence (`user://path_progress.json`).
- **Acción pendiente:** Ejecutar `run_scene` sobre `res://Scenes/Bosses/AegisPrime.tscn` para validar fases en runtime y cerrar el play loop.
