"""Export selected Blender mesh objects to the point-line JSON format."""

import argparse
import json
import math
import re
import sys
from pathlib import Path

import bpy


def _linear_to_srgb(channel):
    if channel <= 0.0031308:
        return channel * 12.92
    return 1.055 * math.pow(channel, 1.0 / 2.4) - 0.055


def _color_hex(color):
    channels = [max(0.0, min(1.0, _linear_to_srgb(value))) for value in color[:3]]
    return "#" + "".join(f"{round(channel * 255):02x}" for channel in channels)


def _arguments():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--output-dir",
        type=Path,
        default=Path(bpy.path.abspath("//Data/Points")),
        help="Directory for generated JSON files (default: project-relative Data/Points).",
    )
    parser.add_argument("--point-size", type=float, default=0.1)
    parser.add_argument("--line-thickness", type=float, default=0.05)
    parser.add_argument(
        "--surface-only",
        action="store_true",
        help="Omit vertices that are not part of a polygon.",
    )
    args = parser.parse_args(argv)
    if args.point_size <= 0.0 or args.line_thickness <= 0.0:
        parser.error("--point-size and --line-thickness must be greater than zero")
    return args


def export_selected_meshes():
    args = _arguments()
    objects = [obj for obj in bpy.context.selected_objects if obj.type == "MESH"]
    if not objects:
        raise RuntimeError("Select at least one mesh object before running the exporter.")

    args.output_dir.mkdir(parents=True, exist_ok=True)
    depsgraph = bpy.context.evaluated_depsgraph_get()
    exported = []

    for obj in objects:
        evaluated_obj = obj.evaluated_get(depsgraph)
        mesh = evaluated_obj.to_mesh()
        try:
            visible_vertices = {
                vertex.index
                for vertex in mesh.vertices
            }
            if args.surface_only:
                surface_indices = {
                    vertex_index
                    for polygon in mesh.polygons
                    for vertex_index in polygon.vertices
                }
                visible_vertices.intersection_update(surface_indices)

            source_color = obj.color
            points = []
            index_map = {}
            for vertex in mesh.vertices:
                if vertex.index not in visible_vertices:
                    continue
                position = evaluated_obj.matrix_world @ vertex.co
                index_map[vertex.index] = len(points)
                points.append(
                    {
                        "pos": [round(position.x, 6), round(position.y, 6), round(position.z, 6)],
                        "color": _color_hex(source_color),
                        "size": args.point_size,
                    }
                )

            lines = []
            for edge in mesh.edges:
                if edge.vertices[0] not in index_map or edge.vertices[1] not in index_map:
                    continue
                lines.append(
                    {
                        "from": index_map[edge.vertices[0]],
                        "to": index_map[edge.vertices[1]],
                        "color": "#222222",
                        "thickness": args.line_thickness,
                    }
                )

            safe_name = re.sub(r"[^A-Za-z0-9_-]+", "_", obj.name).strip("_") or "mesh"
            output_path = args.output_dir / f"{safe_name}.json"
            output_path.write_text(
                json.dumps({"points": points, "lines": lines}, indent=2) + "\n",
                encoding="utf-8",
            )
            exported.append((output_path, len(points), len(lines)))
        finally:
            evaluated_obj.to_mesh_clear()

    for output_path, point_count, line_count in exported:
        print(f"Exported {point_count} points and {line_count} lines to {output_path}")


if __name__ == "__main__":
    export_selected_meshes()
