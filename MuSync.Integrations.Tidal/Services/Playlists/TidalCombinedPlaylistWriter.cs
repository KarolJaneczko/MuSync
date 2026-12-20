using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Exceptions;
using MuSync.Integrations.Tidal.Models.Api;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Playlists;

public sealed class TidalCombinedPlaylistWriter(
    TidalApiClient client,
    ILogger logger)
{
    private const string UnplayableReason = "skipped, the catalogue does not serve it";

    public async Task<TidalCombinedPlaylistResult> RebuildAsync(
        string name,
        TidalLibrary library,
        CancellationToken cancellationToken)
    {
        var existing = await FindByNameAsync(name, cancellationToken).ConfigureAwait(false);

        var created = await CreateAsync(name, cancellationToken).ConfigureAwait(false);

        var distinct = GetDistinctItems(library);
        var unplayable = distinct.Where(song => song.IsUnplayable).ToList();
        var candidates = distinct.Where(song => !song.IsUnplayable).ToList();

        var rejected = await AddItemsAsync(created, candidates, cancellationToken).ConfigureAwait(false);
        var added = candidates.Count - rejected.Count;

        logger.LogInformation("Built \"{PlaylistName}\" with {AddedCount} of {ItemCount} items", name, added, distinct.Count);

        List<(string Type, string Id, string Reason)> skipped =
        [
            .. unplayable.Select(song => (song.Type, song.Id, UnplayableReason)),
            .. rejected.Select(item => (item.Song.Type, item.Song.Id, item.Reason)),
        ];

        if (candidates.Count > 0 && added == 0)
        {
            logger.LogWarning("Tidal accepted none of the {ItemCount} items - keeping the previous \"{PlaylistName}\"", candidates.Count, name);
            return new TidalCombinedPlaylistResult(null, [], [], skipped);
        }

        foreach (var playlistId in existing)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await client.DeleteAsync(
                    TidalApiQuery.Path(TidalConstants.ApiPaths.PlaylistFormat, playlistId),
                    cancellationToken)
                .ConfigureAwait(false);

            logger.LogInformation("Removed the previous \"{PlaylistName}\" ({PlaylistId})", name, playlistId);
        }

        var rejectedKeys = rejected.Select(item => (item.Song.Type, item.Song.Id)).ToHashSet();

        return new TidalCombinedPlaylistResult(
            created,
            existing,
            [.. candidates.Select(song => (song.Type, song.Id)).Where(key => !rejectedKeys.Contains(key))],
            skipped);
    }

    #region Tidal calls

    private async Task<List<string>> FindByNameAsync(string name, CancellationToken cancellationToken)
    {
        var found = new List<string>();
        const string path = $"{TidalConstants.ApiPaths.CollectionPlaylists}?include=items";

        await foreach (var page in client.GetAllPagesAsync(path, cancellationToken).ConfigureAwait(false))
        {
            var included = page.IncludedByKey();

            found.AddRange(page.Data
                .Where(identifier => identifier.Type == TidalConstants.ResourceTypes.Playlists
                                     && included.TryGetValue(identifier.SelfKey, out var resource)
                                     && string.Equals(resource.GetString("name"), name, StringComparison.OrdinalIgnoreCase))
                .Select(identifier => identifier.Id));
        }

        return found;
    }

    private async Task<string> CreateAsync(string name, CancellationToken cancellationToken)
    {
        var response = await client.PostAsync(TidalConstants.ApiPaths.Playlists, new
        {
            data = new
            {
                type = TidalConstants.ResourceTypes.Playlists,
                attributes = new
                {
                    name,
                    accessType = TidalConstants.AttributeValues.Unlisted,
                },
            },
        }, cancellationToken).ConfigureAwait(false);

        var created = response.Data.FirstOrDefault()?.Id;

        return string.IsNullOrWhiteSpace(created)
            ? throw new TidalApiException($"Tidal has not returned the id of the created playlist \"{name}\".")
            : created;
    }

    private async Task<List<RejectedItem>> AddItemsAsync(
        string playlistId,
        List<TidalMusicSong> items,
        CancellationToken cancellationToken)
    {
        var path = TidalApiQuery.Path(TidalConstants.ApiPaths.PlaylistItemsFormat, playlistId);
        var rejected = new List<RejectedItem>();

        foreach (var chunk in items.Chunk(TidalConstants.Limits.PlaylistItemsChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var response = await client.PostAsync(path, new
                {
                    data = chunk.Select(song => new { id = song.Id, type = song.Type }).ToList(),
                }, cancellationToken).ConfigureAwait(false);

                rejected.AddRange(GetSkipped(chunk, response));
            }
            catch (TidalApiException ex)
            {
                logger.LogWarning(ex, "Cannot add {ItemCount} items to \"{PlaylistId}\"", chunk.Length, playlistId);

                var reason = ex.StatusCode is { } status
                    ? $"the batch was refused (HTTP {(int)status})"
                    : "the batch was refused";

                rejected.AddRange(chunk.Select(song => new RejectedItem(song, reason)));
            }
        }

        return rejected;
    }

    private List<RejectedItem> GetSkipped(TidalMusicSong[] chunk, TidalApiDocument response)
    {
        var skipped = response.GetSkippedItems();

        if (skipped.Count == 0)
        {
            return [];
        }

        var undocumented = skipped
            .Where(item => item.Reason != TidalConstants.SkipReasons.NotFound)
            .Select(item => item.Reason)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (undocumented.Count > 0)
        {
            var reasons = string.Join(", ", undocumented);

            logger.LogWarning(
                "Tidal skipped items for an undocumented reason ({Reasons}) - writing off the whole batch of {ItemCount}",
                reasons,
                chunk.Length);

            return [.. chunk.Select(song => new RejectedItem(song, $"the batch carried an undocumented skip reason: {reasons}"))];
        }

        var skippedKeys = skipped.Select(item => item.SelfKey).ToHashSet(StringComparer.Ordinal);

        logger.LogWarning(
            "Tidal skipped {SkippedCount} of {ItemCount} items as {Reason}",
            skipped.Count,
            chunk.Length,
            TidalConstants.SkipReasons.NotFound);

        return
        [
            .. chunk
                .Where(song => skippedKeys.Contains(TidalApiResource.Key(song.Type, song.Id)))
                .Select(song => new RejectedItem(song, $"skipped by Tidal: {TidalConstants.SkipReasons.NotFound}"))
        ];
    }

    #endregion Tidal calls

    private sealed record RejectedItem(TidalMusicSong Song, string Reason);

    private static List<TidalMusicSong> GetDistinctItems(TidalLibrary library)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        return
        [
            .. library.Playlists
                .SelectMany(entry => entry.Songs)
                .Where(song => seen.Add(TidalApiResource.Key(song.Type, song.Id)))
        ];
    }
}