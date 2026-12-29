using Microsoft.EntityFrameworkCore;
using MuSync.Core.Entities.Music.Discographies;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Discographies;

public sealed class TidalDiscographyWriter(DatabaseService databaseService)
{
    public async Task<List<(string TidalId, int TidalDiscographyId, string Artist)>> EnsureTrackedAsync(CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);
        var discographies = database.TidalDiscographies;

        var untracked = await database.TidalArtists
            .Where(artist => !discographies.Any(entry => entry.TidalArtistId == artist.Id))
            .OrderBy(artist => artist.Id)
            .Select(artist => new { artist.Id, artist.ArtistId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        discographies.AddRange(untracked.Select(artist => new TidalDiscography
        {
            Discography = new MusicDiscography { ArtistId = artist.ArtistId },
            TidalArtistId = artist.Id,
            IsChecked = false,
            IsUpdated = null,
        }));

        if (untracked.Count > 0)
        {
            await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var artists = await discographies
            .Select(entry => new { entry.Id, entry.TidalArtist.TidalId, entry.TidalArtist.Artist.Name })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. artists.Select(entry => (entry.TidalId, entry.Id, entry.Name))];
    }

    public async Task<List<TidalMusicRelease>> GetSavedReleasesAsync(CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        var rows = await database.TidalReleases
            .AsNoTracking()
            .Include(row => row.Release)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(TidalMusicRelease.Create)];
    }

    public async Task ApplyResultsAsync(
        IReadOnlyCollection<TidalDiscographyResult> results,
        CancellationToken cancellationToken)
    {
        if (results.Count == 0)
        {
            return;
        }

        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        var ids = results.Select(result => result.TidalDiscographyId).ToList();

        var rows = await database.TidalDiscographies
            .Where(entry => ids.Contains(entry.Id))
            .ToDictionaryAsync(entry => entry.Id, cancellationToken)
            .ConfigureAwait(false);

        foreach (var result in results)
        {
            if (rows.TryGetValue(result.TidalDiscographyId, out var row))
            {
                row.IsUpdated = result.Missing.Count > 0;
            }
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}