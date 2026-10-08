# Point-line structure renderer

The point-line system renders low-detail environment structures with one
`MultiMeshInstance3D` for points and one for line segments per structure. Its
shared quad mesh is only 72 bytes of position data; per-instance transforms
and colors are additional GPU data and are not included in that geometry
estimate. For the benchmark's 2,000 points and 1,000 lines, the estimated
instance payload is about 192,000 bytes (3,000 instances at 64 bytes each).
Consequently, the shared-mesh estimate is not a claim that total VRAM stays
below 100 KB.

## Run the visual showcase

Open `Scenes/VisualTests/PointLineShowcase.tscn` in Godot and run it:

- `F1` switches between the point/line MultiMesh structures and a simple
  traditional-mesh comparison.
- `1`, `2`, and `3` apply cel-shade, pixel-art, and low-poly styles.
- The overlay shows FPS and Godot's total draw-call monitor for the current
  frame. These are whole-frame metrics, not renderer-only counters.

The sample structures are in `Data/Points/`. `StructureBuilder.Build(id)`
loads `res://Data/Points/{id}.json`, validates it through `PointLineData`, and
creates point and line renderers. The data format is:

```json
{
  "points": [
    { "pos": [0, 0, 0], "color": "#d79a60", "size": 0.1 }
  ],
  "lines": [
    { "from": 0, "to": 1, "color": "#222222", "thickness": 0.05 }
  ]
}
```

Point sizes and line thicknesses are world-space units. Indices are zero-based.
`size` and `thickness` may be omitted to use the defaults passed to
`PointLineData.Load`.

## Blender exporter

Select one or more mesh objects and run
`Scripts/Blender/export_mesh_to_points.py` from Blender's scripting workspace.
It writes one JSON file per selected mesh under `//Data/Points` (relative to
the `.blend` file). Blender background invocation can pass arguments after
`--`, for example:

```text
blender --background scene.blend --python Scripts/Blender/export_mesh_to_points.py -- --output-dir Data/Points --surface-only
```

`--surface-only` excludes vertices not referenced by any polygon.
`--point-size` and `--line-thickness` override the defaults. The exporter uses
the evaluated mesh and world transform, and requires Blender's bundled
`bpy` module; running it with system Python alone is not supported.

## Benchmark and interpretation

Run `Tests/PointLineRendererTestRunner.tscn` headlessly to create ten groups
with 2,000 points and 1,000 lines total and report FPS, draw calls, shared
geometry estimate, and estimated instance bytes. The runner verifies the
instance counts and expected number of renderer pairs.

Headless rendering does not exercise the Intel HD GPU. A zero draw-call or
buffer-memory monitor value means the metric was unavailable in that
environment, not that the renderer used zero resources. Use the interactive
showcase on the target machine to measure Compatibility-renderer behavior;
the FPS and memory targets are not considered met without nonzero,
device-specific measurements.
