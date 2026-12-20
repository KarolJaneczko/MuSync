namespace MuSync.Integrations.Tidal.Clients;

/// <summary>The parts of a request path that every reader and writer builds the same way.</summary>
internal static class TidalApiQuery
{
    /// <summary>A path from one of <c>TidalConstants.ApiPaths</c>' formats, with the id escaped.</summary>
    public static string Path(string format, string id) => string.Format(format, Uri.EscapeDataString(id));

    /// <summary>The <c>filter[id]</c> query of a batch read; the brackets stay percent-encoded, as Tidal expects them.</summary>
    public static string IdFilter(IEnumerable<string> ids) =>
        string.Join('&', ids.Select(id => $"filter%5Bid%5D={Uri.EscapeDataString(id)}"));
}
