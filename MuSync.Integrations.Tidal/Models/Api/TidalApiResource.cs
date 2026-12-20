using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MuSync.Integrations.Tidal.Models.Api;

public sealed class TidalApiResource
{
    [JsonPropertyName("id")] public string Id { get; set; } = string.Empty;

    [JsonPropertyName("type")] public string Type { get; set; } = string.Empty;

    [JsonPropertyName("attributes")] public JsonElement Attributes { get; set; }

    [JsonPropertyName("meta")] public JsonElement Meta { get; set; }

    [JsonPropertyName("relationships")] public Dictionary<string, TidalApiRelationship> Relationships { get; set; } = [];

    public static string Key(string type, string id) => $"{type}/{id}";

    public string SelfKey => Key(Type, Id);

    public string? GetString(string name) => ReadString(Attributes, name);

    public int? GetInt32(string name) => ReadInt32(Attributes, name);

    public double? GetDouble(string name) => GetProperty(Attributes, name) is { ValueKind: JsonValueKind.Number } value
                                             && value.TryGetDouble(out var number)
        ? number
        : null;

    public string? GetNestedString(string objectName, string name) =>
        GetProperty(Attributes, objectName) is { } nested ? ReadString(nested, name) : null;

    public bool? GetBoolean(string name) => GetProperty(Attributes, name) switch
    {
        { ValueKind: JsonValueKind.True } => true,
        { ValueKind: JsonValueKind.False } => false,
        _ => null,
    };

    public DateTimeOffset? GetDateTimeOffset(string name) => ParseDate(GetString(name));

    public DateTimeOffset? GetMetaDateTimeOffset(string name) => ParseDate(ReadString(Meta, name));

    public List<string> GetStrings(string name)
    {
        if (GetProperty(Attributes, name) is not { ValueKind: JsonValueKind.Array } items)
        {
            return [];
        }

        return
        [
            .. items.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString()!)
        ];
    }

    public string? GetFirstExternalLink()
    {
        if (GetProperty(Attributes, "externalLinks") is not { ValueKind: JsonValueKind.Array } links)
        {
            return null;
        }

        foreach (var link in links.EnumerateArray())
        {
            if (ReadString(link, "href") is { } href)
            {
                return href;
            }
        }

        return null;
    }

    public string? GetLargestImageHref()
    {
        if (GetProperty(Attributes, "files") is not { ValueKind: JsonValueKind.Array } files)
        {
            return null;
        }

        string? href = null;
        var widest = -1;

        foreach (var file in files.EnumerateArray())
        {
            if (ReadString(file, "href") is not { } link)
            {
                continue;
            }

            var width = file.TryGetProperty("meta", out var meta) ? ReadInt32(meta, "width") ?? 0 : 0;

            if (width <= widest)
            {
                continue;
            }

            widest = width;
            href = link;
        }

        return href;
    }

    public IReadOnlyList<TidalApiResource> RelatedIdentifiers(string relationship) =>
        Relationships.TryGetValue(relationship, out var value) ? value.Data : [];
    
    public static IEnumerable<TidalApiResource> GetRelatedResources(
        TidalApiResource? resource,
        string relationship,
        Dictionary<string, TidalApiResource> included) =>
        resource is null
            ? []
            : resource.RelatedIdentifiers(relationship)
                .Select(related => included.GetValueOrDefault(related.SelfKey))
                .OfType<TidalApiResource>();

    private static JsonElement? GetProperty(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : null;

    private static string? ReadString(JsonElement element, string name) =>
        GetProperty(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static int? ReadInt32(JsonElement element, string name) =>
        GetProperty(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var number)
            ? number
            : null;

    private static DateTimeOffset? ParseDate(string? text) =>
        DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;
}