using System.Text.Json;
using System.Text.Json.Serialization;
using MuSync.Integrations.Tidal.Serialization;

namespace MuSync.Integrations.Tidal.Models.Api;

public sealed class TidalApiDocument
{
    [JsonPropertyName("data")]
    [JsonConverter(typeof(JsonSingleOrArrayConverter<TidalApiResource>))]
    public List<TidalApiResource> Data { get; init; } = [];

    [JsonPropertyName("included")] public List<TidalApiResource> Included { get; init; } = [];

    [JsonPropertyName("links")] public TidalApiLinks? Links { get; init; }

    [JsonPropertyName("meta")] public JsonElement Meta { get; init; }

    public List<TidalSkippedItem> GetSkippedItems()
    {
        if (Meta.ValueKind != JsonValueKind.Object
            || !Meta.TryGetProperty("skipped", out var skipped)
            || skipped.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return
        [
            .. skipped.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object)
                .Select(item => new TidalSkippedItem(
                    GetString(item, "id"),
                    GetString(item, "type"),
                    GetString(item, "reason")))
        ];
    }

    private static string GetString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    public Dictionary<string, TidalApiResource> IncludedByKey()
    {
        var map = new Dictionary<string, TidalApiResource>(StringComparer.Ordinal);
        foreach (var resource in Included)
        {
            map[TidalApiResource.Key(resource.Type, resource.Id)] = resource;
        }

        return map;
    }
}