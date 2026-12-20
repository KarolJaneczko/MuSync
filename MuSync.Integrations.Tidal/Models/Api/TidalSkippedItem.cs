namespace MuSync.Integrations.Tidal.Models.Api;

public sealed record TidalSkippedItem(string Id, string Type, string Reason)
{
    public string SelfKey => TidalApiResource.Key(Type, Id);
}