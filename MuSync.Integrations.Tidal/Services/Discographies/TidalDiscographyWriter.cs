using Microsoft.EntityFrameworkCore;
using MuSync.Core.Entities.Music.Discographies;
using MuSync.Core.Services;
using MuSync.Shared.Functionalities;

namespace MuSync.Integrations.Tidal.Services.Discographies;

public sealed class TidalDiscographyWriter(DatabaseService databaseService)
{
    public async Task<List<(string TidalId, int TidalDiscographyId)>> EnsureTrackedAsync(CancellationToken cancellationToken)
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
            .Select(entry => new { entry.Id, entry.TidalArtist.TidalId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. artists.Select(entry => (entry.TidalId, entry.Id))];
    }

    public async Task<HashSet<string>> GetCollectionReleaseIdsAsync(CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        return await database.TidalReleases
            .Select(entry => entry.TidalId)
            .ToHashSetAsync(StringComparer.Ordinal, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<string?> GetArtistTidalIdAsync(int tidalDiscographyId, CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        return await database.TidalDiscographies
            .Where(entry => entry.Id == tidalDiscographyId)
            .Select(entry => entry.TidalArtist.TidalId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    /// <returns>The names of the artists with releases missing from the database.</returns>
    public async Task<List<string>> ApplyResultsAsync(
        IReadOnlyCollection<(int TidalDiscographyId, bool HasNewMaterial)> results,
        CancellationToken cancellationToken)
    {
        if (results.Count == 0)
        {
            return [];
        }

        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        var ids = results.Select(result => result.TidalDiscographyId).ToList();

        var rows = await database.TidalDiscographies
            .Include(entry => entry.TidalArtist.Artist)
            .Where(entry => ids.Contains(entry.Id))
            .ToDictionaryAsync(entry => entry.Id, cancellationToken)
            .ConfigureAwait(false);

        foreach (var (tidalDiscographyId, hasNewMaterial) in results)
        {
            if (rows.TryGetValue(tidalDiscographyId, out var row))
            {
                row.IsUpdated = hasNewMaterial;
            }
        }

        await database.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return
        [
            .. rows.Values
                .Where(row => row.IsUpdated == true)
                .Select(row => row.TidalArtist.Artist.Name)
                .Order(StringComparer.CurrentCultureIgnoreCase),
        ];
    }

    public async Task<DiscographyBoard> GetBoardAsync(CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        var rows = await database.TidalDiscographies
            .Select(entry => new
            {
                entry.Id,
                entry.IsChecked,
                entry.IsUpdated,
                entry.TidalArtist.Artist.Name,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new DiscographyBoard(
            ToCheck: ToRows(rows
                .Where(row => !row.IsChecked)
                .Select(row => (row.Id, row.Name))),
            UpToDate: ToRows(rows
                .Where(row => row.IsChecked && row.IsUpdated != true)
                .Select(row => (row.Id, row.Name))),
            Updated: ToRows(rows
                .Where(row => row.IsChecked && row.IsUpdated == true)
                .Select(row => (row.Id, row.Name))));

        static List<DiscographyBoardRow> ToRows(IEnumerable<(int Id, string Name)> source) =>
        [
            .. source
                .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(row => new DiscographyBoardRow(row.Id, row.Name))
        ];
    }

    public async Task MarkCheckedAsync(int tidalDiscographyId, CancellationToken cancellationToken)
    {
        await using var database = await databaseService.OpenAsync(cancellationToken).ConfigureAwait(false);

        await database.TidalDiscographies
            .Where(entry => entry.Id == tidalDiscographyId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.IsChecked, true), cancellationToken)
            .ConfigureAwait(false);
    }
}