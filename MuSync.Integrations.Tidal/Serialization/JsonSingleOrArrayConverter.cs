using System.Text.Json;
using System.Text.Json.Serialization;

namespace MuSync.Integrations.Tidal.Serialization;

public sealed class JsonSingleOrArrayConverter<T> : JsonConverter<List<T>>
{
    public override List<T> Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options) => reader.TokenType switch
    {
        JsonTokenType.Null => [],
        JsonTokenType.StartArray => JsonSerializer.Deserialize<List<T>>(ref reader, options) ?? [],
        _ => JsonSerializer.Deserialize<T>(ref reader, options) is { } single ? [single] : [],
    };

    public override void Write(Utf8JsonWriter writer, List<T> value, JsonSerializerOptions options) =>
        JsonSerializer.Serialize(writer, value, options);
}