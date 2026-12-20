using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Artists;

public sealed class TidalArtistsReader(
    TidalApiClient client,
    ILogger logger)
{
    public async Task<(List<TidalMusicArtist> Artists, bool ReadWholeCollection)> ReadAsync(CancellationToken cancellationToken)
    {
        var artists = new List<TidalMusicArtist>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pages = 0;
        const string path = $"{TidalConstants.ApiPaths.CollectionArtists}?include=items,items.profileArt,items.roles";

        logger.LogInformation("Fetching followed artists...");

        await foreach (var page in client.GetAllPagesAsync(path, cancellationToken).ConfigureAwait(false))
        {
            pages++;
            var included = page.IncludedByKey();

            artists.AddRange(page.Data
                .Where(identifier =>
                    identifier.Type == TidalConstants.ResourceTypes.Artists && seen.Add(identifier.Id))
                .Select(identifier => TidalMusicArtist.Create(identifier, included.GetValueOrDefault(identifier.SelfKey), included)));
        }

        return (artists, pages < TidalConstants.Limits.MaxPages);
    }
}