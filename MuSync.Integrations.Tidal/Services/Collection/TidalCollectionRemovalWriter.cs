using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Collection;

public sealed class TidalCollectionRemovalWriter(
    TidalApiClient client,
    ILogger logger)
{
    public async Task RemoveAsync(
        IReadOnlyCollection<TidalMusicRelease> releases,
        CancellationToken cancellationToken)
    {
        if (releases.Count == 0)
        {
            return;
        }

        logger.LogInformation("Removing {ReleaseCount} releases from the Tidal collection...", releases.Count);

        foreach (var chunk in releases.Chunk(TidalConstants.Limits.CollectionRemovalChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            await client.DeleteAsync(TidalConstants.ApiPaths.CollectionAlbums, new
            {
                data = chunk.Select(release => new { id = release.Id, type = TidalConstants.ResourceTypes.Albums }).ToList(),
            }, cancellationToken).ConfigureAwait(false);
        }

        logger.LogInformation("Collection: removed {RemovedCount} releases from the Tidal collection", releases.Count);
    }
}