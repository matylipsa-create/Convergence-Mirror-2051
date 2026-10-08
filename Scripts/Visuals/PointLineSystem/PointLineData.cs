using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Godot;

namespace Sinerys.Vision.Visuals.PointLineSystem;

public readonly record struct PointInstanceData(Vector3 Position, Color Color, float Size);

public readonly record struct LineInstanceData(int FromIndex, int ToIndex, Color Color, float Thickness);

public sealed class PointLineData
{
    private const int MaximumElements = 100_000;

    private PointLineData(PointInstanceData[] points, LineInstanceData[] lines)
    {
        Points = points;
        Lines = lines;
    }

    public IReadOnlyList<PointInstanceData> Points { get; }
    public IReadOnlyList<LineInstanceData> Lines { get; }

    public static PointLineData Load(string path, float defaultPointSize, float defaultLineThickness)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Point-line data path cannot be empty.", nameof(path));
        if (!float.IsFinite(defaultPointSize) || defaultPointSize <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(defaultPointSize));
        if (!float.IsFinite(defaultLineThickness) || defaultLineThickness <= 0.0f)
            throw new ArgumentOutOfRangeException(nameof(defaultLineThickness));

        string json = ReadText(path);
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Point-line data root must be a JSON object.");

            PointInstanceData[] points = ParsePoints(
                root.TryGetProperty("points", out JsonElement pointArray) ? pointArray : default,
                defaultPointSize);
            LineInstanceData[] lines = ParseLines(
                root.TryGetProperty("lines", out JsonElement lineArray) ? lineArray : default,
                points.Length,
                defaultLineThickness);
            return new PointLineData(points, lines);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Point-line data '{path}' contains invalid JSON.", exception);
        }
    }

    private static string ReadText(string path)
    {
        if (path.StartsWith("res://", StringComparison.Ordinal) ||
            path.StartsWith("user://", StringComparison.Ordinal))
        {
            if (!Godot.FileAccess.FileExists(path))
                throw new FileNotFoundException($"Point-line data was not found: '{path}'.");
            return Godot.FileAccess.GetFileAsString(path);
        }

        return File.ReadAllText(path);
    }

    private static PointInstanceData[] ParsePoints(JsonElement element, float defaultSize)
    {
        if (element.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Point-line data must contain a 'points' array.");
        if (element.GetArrayLength() > MaximumElements)
            throw new InvalidDataException($"Point count exceeds the limit of {MaximumElements}.");

        var points = new PointInstanceData[element.GetArrayLength()];
        int index = 0;
        foreach (JsonElement point in element.EnumerateArray())
        {
            if (point.ValueKind != JsonValueKind.Object ||
                !point.TryGetProperty("pos", out JsonElement position) ||
                !point.TryGetProperty("color", out JsonElement color))
            {
                throw new InvalidDataException($"Point {index} must define 'pos' and 'color'.");
            }

            Vector3 parsedPosition = ParseVector3(position, $"points[{index}].pos");
            Color parsedColor = ParseColor(color, $"points[{index}].color");
            float size = point.TryGetProperty("size", out JsonElement sizeElement)
                ? ParsePositiveFloat(sizeElement, $"points[{index}].size")
                : defaultSize;
            points[index++] = new PointInstanceData(parsedPosition, parsedColor, size);
        }

        return points;
    }

    private static LineInstanceData[] ParseLines(
        JsonElement element,
        int pointCount,
        float defaultThickness)
    {
        if (element.ValueKind == JsonValueKind.Undefined)
            return Array.Empty<LineInstanceData>();
        if (element.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("'lines' must be a JSON array.");
        if (element.GetArrayLength() > MaximumElements)
            throw new InvalidDataException($"Line count exceeds the limit of {MaximumElements}.");

        var lines = new LineInstanceData[element.GetArrayLength()];
        int index = 0;
        foreach (JsonElement line in element.EnumerateArray())
        {
            if (line.ValueKind != JsonValueKind.Object ||
                !line.TryGetProperty("from", out JsonElement fromElement) ||
                !line.TryGetProperty("to", out JsonElement toElement) ||
                !line.TryGetProperty("color", out JsonElement colorElement))
            {
                throw new InvalidDataException($"Line {index} must define 'from', 'to', and 'color'.");
            }

            int from = ParseIndex(fromElement, $"lines[{index}].from");
            int to = ParseIndex(toElement, $"lines[{index}].to");
            if (from >= pointCount || to >= pointCount || from == to)
                throw new InvalidDataException($"Line {index} has invalid endpoint indices.");

            Color color = ParseColor(colorElement, $"lines[{index}].color");
            float thickness = line.TryGetProperty("thickness", out JsonElement thicknessElement)
                ? ParsePositiveFloat(thicknessElement, $"lines[{index}].thickness")
                : defaultThickness;
            lines[index++] = new LineInstanceData(from, to, color, thickness);
        }

        return lines;
    }

    private static Vector3 ParseVector3(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != 3)
            throw new InvalidDataException($"{name} must contain exactly three numeric values.");

        float x = ReadFiniteFloat(element[0], $"{name}[0]");
        float y = ReadFiniteFloat(element[1], $"{name}[1]");
        float z = ReadFiniteFloat(element[2], $"{name}[2]");
        return new Vector3(x, y, z);
    }

    private static Color ParseColor(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.String)
            throw new InvalidDataException($"{name} must be an HTML color string.");

        string value = element.GetString() ?? string.Empty;
        if (!value.StartsWith('#') || (value.Length is not 7 and not 9))
            throw new InvalidDataException($"{name} must be a #RRGGBB or #RRGGBBAA color.");

        try
        {
            return Color.FromHtml(value);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException($"{name} contains an invalid color '{value}'.", exception);
        }
    }

    private static int ParseIndex(JsonElement element, string name)
    {
        if (!element.TryGetInt32(out int value) || value < 0)
            throw new InvalidDataException($"{name} must be a non-negative integer.");
        return value;
    }

    private static float ParsePositiveFloat(JsonElement element, string name)
    {
        float value = ReadFiniteFloat(element, name);
        if (value <= 0.0f)
            throw new InvalidDataException($"{name} must be positive.");
        return value;
    }

    private static float ReadFiniteFloat(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Number ||
            !element.TryGetSingle(out float value) ||
            !float.IsFinite(value))
        {
            throw new InvalidDataException($"{name} must be a finite number.");
        }

        return value;
    }
}
