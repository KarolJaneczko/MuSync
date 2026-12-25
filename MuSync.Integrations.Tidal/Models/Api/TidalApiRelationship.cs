using MuSync.Integrations.Tidal.Serialization;
using System.Text.Json.Serialization;

namespace MuSync.Integrations.Tidal.Models.Api;

public sealed class TidalApiRelationship
{
    [JsonPropertyName("data")]
    [JsonConverter(typeof(JsonSingleOrArrayConverter<TidalApiResource>))]
    public List<TidalApiResource> Data { get; set; } = [];

    [JsonPropertyName("links")] public TidalApiLinks? Links { get; set; }
}