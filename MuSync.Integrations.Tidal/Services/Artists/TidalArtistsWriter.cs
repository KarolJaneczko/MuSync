using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Artists;

public sealed class TidalArtistsWriter(
    DatabaseService databaseService,
    ILogger logger)
{
    public async Task WriteAsync(
        IReadOnlyCollection<TidalMusicArtist> followed,
        bool readWholeCollection,
        CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        var stored = await database.TidalArtists
            .ToDictionaryAsync(row => row.TidalId, StringComparer.Ordinal, cancellationToken)
            .ConfigureAwait(false);

        var reported = followed.Select(artist => artist.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var artist in followed.Where(artist => artist.HasDetails))
        {
            if (stored.TryGetValue(artist.Id, out var row))
            {
                artist.ApplyTo(row);
            }
        }

        var newlyFollowed = followed.Where(artist => !stored.ContainsKey(artist.Id)).ToList();
        database.TidalArtists.AddRange(newlyFollowed.Select(artist => artist.ToNewRow()));

        var notReported = stored.Values.Where(row => !reported.Contains(row.TidalId)).ToList();

        if (readWholeCollection && followed.Count == 0 && stored.Count > 0)
        {
            logger.LogWarning(
                "Tidal returned no followed artists but {StoredCount} are stored - nothing was removed",
                stored.Count);
            readWholeCollection = false;
        }

        if (readWholeCollection)
        {
            database.TidalArtists.RemoveRange(notReported);
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Followed artists: {ArtistCount} in the database, {AddedCount} new, {RemovedCount} unfollowed",
            await database.TidalArtists.CountAsync(cancellationToken).ConfigureAwait(false),
            newlyFollowed.Count,
            readWholeCollection ? notReported.Count : 0);
    }
}