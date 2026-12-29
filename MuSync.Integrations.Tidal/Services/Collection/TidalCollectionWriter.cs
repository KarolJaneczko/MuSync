using Microsoft.EntityFrameworkCore;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Collection;

public sealed class TidalCollectionWriter(DatabaseService databaseService)
{
    public async Task<string> WriteAsync(
        IReadOnlyCollection<TidalMusicRelease> releases,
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
            else
            {
                release.ApplyTo(row);
                overwritten++;
            }
        }

        database.TidalReleases.AddRange(added.Select(release => release.ToNewRow()));

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var total = await database.TidalReleases.CountAsync(cancellationToken).ConfigureAwait(false);

        return $"{total} releases in the database, {added.Count} new, {overwritten} overwritten";
    }
}