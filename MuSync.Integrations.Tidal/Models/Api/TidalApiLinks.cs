using System.Text.Json.Serialization;

namespace MuSync.Integrations.Tidal.Models.Api;

public sealed class TidalApiLinks
{
    [JsonPropertyName("next")] public string? Next { get; set; }
}