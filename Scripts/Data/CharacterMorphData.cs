using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ConquerOfDarkness.Data;

public sealed class CharacterMorphData
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public Dictionary<string, float> BlendShapes { get; set; } = new(StringComparer.Ordinal);
    public string CorruptedPalette { get; set; } = "Frozen_Gelid";

    public CharacterMorphData GenerateReversorCorruptedCopy()
    {
        if (BlendShapes is null)
        {
            throw new InvalidOperationException("BlendShapes cannot be null.");
        }

        CharacterMorphData copy = new() { CorruptedPalette = CorruptedPalette };
        foreach (KeyValuePair<string, float> blendShape in BlendShapes)
        {
            if (string.IsNullOrWhiteSpace(blendShape.Key) || !float.IsFinite(blendShape.Value))
            {
                throw new InvalidOperationException("Morph data contains an invalid blend shape.");
            }

            copy.BlendShapes.Add(blendShape.Key, blendShape.Value * 1.2f);
        }

        return copy;
    }

    public string Serialize()
    {
        Validate();
        return JsonSerializer.Serialize(this, JsonOptions);
    }

    public static CharacterMorphData? Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        CharacterMorphData? data = JsonSerializer.Deserialize<CharacterMorphData>(json, JsonOptions);
        data?.Validate();
        return data;
    }

    private void Validate()
    {
        if (BlendShapes is null || string.IsNullOrWhiteSpace(CorruptedPalette))
        {
            throw new InvalidOperationException("Character morph data is incomplete.");
        }

        foreach (KeyValuePair<string, float> blendShape in BlendShapes)
        {
            if (string.IsNullOrWhiteSpace(blendShape.Key) || !float.IsFinite(blendShape.Value))
            {
                throw new InvalidOperationException("Character morph data contains an invalid blend shape.");
            }
        }
    }
}
