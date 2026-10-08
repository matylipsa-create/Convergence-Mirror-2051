using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sinerys.Vision.Core.Payloads;

public static class GamePayloadJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string Serialize<T>(T payload) =>
        JsonSerializer.Serialize(payload, Options);

    public static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Options)
        ?? throw new JsonException($"Payload '{typeof(T).Name}' deserialized to null.");
}
