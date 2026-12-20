using System.Diagnostics.CodeAnalysis;
using MuSync.Integrations.Tidal.Serialization;
using System.Text.Json.Serialization;

namespace MuSync.Integrations.Tidal.Models.Api;

[SuppressMessage("ReSharper", "AutoPropertyCanBeMadeGetOnly.Global")]
[SuppressMessage("ReSharper", "ClassNeverInstantiated.Global")]
[SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global")]
public sealed class TidalApiRelationship
{
    [JsonPropertyName("data")]
    [JsonConverter(typeof(JsonSingleOrArrayConverter<TidalApiResource>))]
    public List<TidalApiResource> Data { get; set; } = [];

    [JsonPropertyName("links")] public TidalApiLinks? Links { get; set; }
}