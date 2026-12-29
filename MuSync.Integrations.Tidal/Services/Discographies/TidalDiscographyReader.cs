using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Discographies;

public sealed class TidalDiscographyReader(
    TidalApiClient client,
    string? countryCode,
    IReadOnlyCollection<TidalMusicRelease> savedReleases,
    ILogger logger)
{
    private readonly HashSet<string> _savedReleaseIds = savedReleases.Select(release => release.Id).ToHashSet(StringComparer.Ordinal);

    private readonly ILookup<string, TidalMusicRelease> _savedReleasesByArtist = savedReleases
        .SelectMany(release => release.ArtistIds, (release, artistId) => (release, artistId))
        .ToLookup(pair => pair.artistId, pair => pair.release, StringComparer.Ordinal);

    // Null when Tidal returned nothing about the id.
    private readonly Dictionary<string, TidalMusicRelease?> _releasesById = new(StringComparer.Ordinal);

    /// <summary>Returns each artist as soon as it is compared, in the order Tidal lists them.</summary>
    public async IAsyncEnumerable<TidalDiscographyResult> ReadAsync(
        IReadOnlyList<(string TidalId, int TidalDiscographyId, string Artist)> toCheck,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (toCheck.Count == 0)
        {
            yield break;
        }

        WarnIfCollectionIsEmpty();

        var notCompared = toCheck.ToDictionary(candidate => candidate.TidalId, StringComparer.Ordinal);
        var waiting = new Queue<ListedArtist>();

        const string path = $"{TidalConstants.ApiPaths.CollectionArtists}?include=items,items.albums";

        await foreach (var page in client.GetAllPagesAsync(path, cancellationToken).ConfigureAwait(false))
        {
            var included = page.IncludedByKey();

            foreach (var identifier in page.Data.Where(identifier => identifier.Type == TidalConstants.ResourceTypes.Artists))
            {
                if (!included.TryGetValue(identifier.SelfKey, out var resource) || !notCompared.Remove(identifier.Id, out var candidate))
                {
                    continue;
                }

                var releaseIds = resource.RelatedIdentifiers("albums").Select(related => related.Id).ToList();

                var next = resource.Relationships.GetValueOrDefault("albums")?.Links?.Next;

                await foreach (var releasePage in client.GetAllPagesAsync(next, cancellationToken).ConfigureAwait(false))
                {
                    releaseIds.AddRange(releasePage.Data.Select(related => related.Id));
                }

                waiting.Enqueue(new ListedArtist(candidate.TidalId, candidate.TidalDiscographyId, candidate.Artist, releaseIds));

                await foreach (var result in CompareAsync(waiting, TidalConstants.Limits.IdFilterChunkSize, cancellationToken).ConfigureAwait(false))
                {
                    yield return result;
                }
            }
        }

        await foreach (var result in CompareAsync(waiting, minimumChunkSize: 1, cancellationToken).ConfigureAwait(false))
        {
            yield return result;
        }

        if (notCompared.Count > 0)
        {
            logger.LogWarning(
                "{Count} artists were not compared, Tidal returned nothing about them (unfollowed?): {Artists}",
                notCompared.Count,
                string.Join(", ", notCompared.Values.Select(candidate => candidate.Artist)));
        }
    }

    // Tidal throttles these requests, so only full ones are sent: the last releases of an artist wait for those of the next one.
    private async IAsyncEnumerable<TidalDiscographyResult> CompareAsync(
        Queue<ListedArtist> waiting,
        int minimumChunkSize,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            while (waiting.TryPeek(out var artist) && !GetUnresolvedIds(artist).Any())
            {
                yield return Compare(waiting.Dequeue());
            }

            var chunk = waiting
                .SelectMany(GetUnresolvedIds)
                .Distinct(StringComparer.Ordinal)
                .Take(TidalConstants.Limits.IdFilterChunkSize)
                .ToList();

            if (chunk.Count < minimumChunkSize)
            {
                yield break;
            }

            await ResolveReleasesAsync(chunk, cancellationToken).ConfigureAwait(false);
        }
    }

    // The saved releases are asked for too: the artist's own list leaves some of them out although Tidal still has them.
    private IEnumerable<string> GetUnresolvedIds(ListedArtist artist) => artist.ReleaseIds
        .Concat(_savedReleasesByArtist[artist.TidalId].Select(release => release.Id))
        .Where(id => !_releasesById.ContainsKey(id));

    private async Task ResolveReleasesAsync(List<string> chunk, CancellationToken cancellationToken)
    {
        var query = TidalApiQuery.IdFilter(chunk);
        if (!string.IsNullOrWhiteSpace(countryCode))
        {
            query += $"&countryCode={Uri.EscapeDataString(countryCode)}";
        }

        var page = await client.GetAsync($"{TidalConstants.ApiPaths.Albums}?{query}", cancellationToken).ConfigureAwait(false);

        foreach (var id in chunk)
        {
            _releasesById[id] = null;
        }

        foreach (var resource in page.Data)
        {
            _releasesById[resource.Id] = TidalMusicRelease.Create(resource);
        }
    }

    private TidalDiscographyResult Compare(ListedArtist artist)
    {
        var releases = FilterReleases(artist.ReleaseIds).OrderByDescending(release => release.ReleaseDate);
        var missing = GroupMissing(releases).Select(group => group.First());

        var unavailable = _savedReleasesByArtist[artist.TidalId]
            .Where(release => _releasesById[release.Id] is not { } found || !IsAvailable(found))
            .OrderByDescending(release => release.ReleaseDate);

        return new TidalDiscographyResult(artist.TidalDiscographyId, artist.Artist, [.. missing], [.. unavailable]);
    }

    private IEnumerable<TidalMusicRelease> FilterReleases(IEnumerable<string> releaseIds) => releaseIds
        .Select(id => _releasesById[id] ?? new TidalMusicRelease { Id = id, Title = $"(release {id})" })
        .Where(release => !release.IsRecognizedCompilation)
        .Where(IsAvailable);

    private bool IsAvailable(TidalMusicRelease release) => string.IsNullOrWhiteSpace(countryCode) || release.IsStreamable;

    private IEnumerable<IGrouping<string, TidalMusicRelease>> GroupMissing(IEnumerable<TidalMusicRelease> releases) => releases
        .GroupBy(release => release.Title.Trim(), StringComparer.OrdinalIgnoreCase)
        .Where(group => group.All(release => !_savedReleaseIds.Contains(release.Id)));

    private void WarnIfCollectionIsEmpty()
    {
        if (savedReleases.Count == 0)
        {
            logger.LogWarning("The database holds no saved releases, so every release counts as missing - run the Collection sync first");
        }
    }

    private sealed record ListedArtist(string TidalId, int TidalDiscographyId, string Artist, List<string> ReleaseIds);
}