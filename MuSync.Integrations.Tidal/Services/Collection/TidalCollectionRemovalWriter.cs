using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Collection;

public sealed class TidalCollectionRemovalWriter(TidalApiClient client)
{
    public async Task RemoveAsync(
        IReadOnlyCollection<TidalMusicRelease> releases,
        CancellationToken cancellationToken)
    {
        if (releases.Count == 0)
        {
            return;
        }

        foreach (var chunk in releases.Chunk(TidalConstants.Limits.CollectionRemovalChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            await client.DeleteAsync(TidalConstants.ApiPaths.CollectionAlbums, new
            {
                data = chunk.Select(release => new { id = release.Id, type = TidalConstants.ResourceTypes.Albums }).ToList(),
            }, cancellationToken).ConfigureAwait(false);
        }
    }
}