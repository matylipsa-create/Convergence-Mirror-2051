using Godot;

namespace Sinerys.Vision.Visuals.PointLineSystem;

internal static class PointLineMeshLibrary
{
    private static ArrayMesh? _unitQuad;

    public static ArrayMesh GetUnitQuad()
    {
        if (_unitQuad is not null && GodotObject.IsInstanceValid(_unitQuad))
            return _unitQuad;

        Vector3[] vertices =
        {
            new(-0.5f, -0.5f, 0.0f),
            new(0.5f, -0.5f, 0.0f),
            new(0.5f, 0.5f, 0.0f),
            new(-0.5f, -0.5f, 0.0f),
            new(0.5f, 0.5f, 0.0f),
            new(-0.5f, 0.5f, 0.0f)
        };
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices;
        _unitQuad = new ArrayMesh();
        _unitQuad.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return _unitQuad;
    }

    public const int EstimatedGeometryBytes = 6 * sizeof(float) * 3;
}
