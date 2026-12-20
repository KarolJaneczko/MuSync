using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Collection;

public sealed class TidalCollectionReader(
    TidalApiClient client,
    ILogger logger)
{
    public async Task<List<TidalMusicRelease>> ReadAsync(CancellationToken cancellationToken)
    {
        var releases = new List<TidalMusicRelease>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var withoutDetails = 0;
        const string path = $"{TidalConstants.ApiPaths.CollectionAlbums}?include=items,items.artists";

        logger.LogInformation("Fetching the collection...");

        await foreach (var page in client.GetAllPagesAsync(path, cancellationToken).ConfigureAwait(false))
        {
            var included = page.IncludedByKey();

            foreach (var identifier in page.Data.Where(identifier =>
                         identifier.Type == TidalConstants.ResourceTypes.Albums && seen.Add(identifier.Id)))
            {
                if (included.TryGetValue(identifier.SelfKey, out var resource))
                {
                    releases.Add(TidalMusicRelease.Create(identifier, resource, included));
                }
                else
                {
                    withoutDetails++;
                }
            }
        }

        if (withoutDetails > 0)
        {
            logger.LogWarning(
                "Collection: Tidal returned no details for {Count} releases - they are skipped and stay in the collection",
                withoutDetails);
        }

        return releases;
    }
}