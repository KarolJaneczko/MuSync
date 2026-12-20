using System.Text.Json;
using System.Text.Json.Serialization;

namespace MuSync.Integrations.Tidal.Serialization;

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Api = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static readonly JsonSerializerOptions ApiWrite = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static readonly JsonSerializerOptions Cache = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };
}