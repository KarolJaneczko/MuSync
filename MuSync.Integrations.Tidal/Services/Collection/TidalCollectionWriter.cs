using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Collection;

public sealed class TidalCollectionWriter(
    DatabaseService databaseService,
    ILogger logger)
{
    public async Task WriteAsync(
        IReadOnlyCollection<TidalMusicRelease> releases,
        bool overwriteStored,
        CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        var stored = await database.TidalReleases
            .Include(entry => entry.Release)
            .ToDictionaryAsync(entry => entry.TidalId, StringComparer.Ordinal, cancellationToken)
            .ConfigureAwait(false);

        var added = new List<TidalMusicRelease>();
        var overwritten = 0;

        foreach (var release in releases)
        {
            if (!stored.TryGetValue(release.Id, out var row))
            {
                added.Add(release);
            }
            else if (overwriteStored)
            {
                release.ApplyTo(row);
                overwritten++;
            }
        }

        database.TidalReleases.AddRange(added.Select(release => release.ToNewRow()));

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        logger.LogInformation(
            "Collection: {ReleaseCount} releases in the database, {AddedCount} new, {OverwrittenCount} overwritten",
            await database.TidalReleases.CountAsync(cancellationToken).ConfigureAwait(false),
            added.Count,
            overwritten);
    }
}