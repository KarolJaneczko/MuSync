using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Discographies;

public sealed class TidalDiscographyReader(
    TidalApiClient client,
    string? countryCode,
    IReadOnlySet<string> collectionReleaseIds,
    ILogger logger)
{
    public async Task<List<TidalDiscographyResult>> ReadAsync(
        IReadOnlyList<(string TidalId, int TidalDiscographyId, string Artist)> toCheck,
        CancellationToken cancellationToken)
    {
        if (toCheck.Count == 0)
        {
            return [];
        }

        WarnIfCollectionIsEmpty();

        var candidateTidalIds = toCheck.Select(candidate => candidate.TidalId).ToHashSet(StringComparer.Ordinal);
        var releaseIdsByArtist = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        const string path = $"{TidalConstants.ApiPaths.CollectionArtists}?include=items,items.albums";

        await foreach (var page in client.GetAllPagesAsync(path, cancellationToken).ConfigureAwait(false))
        {
            var included = page.IncludedByKey();

            foreach (var identifier in page.Data.Where(identifier =>
                         identifier.Type == TidalConstants.ResourceTypes.Artists && candidateTidalIds.Contains(identifier.Id)))
            {
                if (!included.TryGetValue(identifier.SelfKey, out var resource))
                {
                    continue;
                }

                var releaseIds = releaseIdsByArtist[identifier.Id] = [];

                releaseIds.AddRange(resource.RelatedIdentifiers("albums").Select(related => related.Id));

                var next = resource.Relationships.GetValueOrDefault("albums")?.Links?.Next;

                await foreach (var releasePage in client.GetAllPagesAsync(next, cancellationToken).ConfigureAwait(false))
                {
                    releaseIds.AddRange(releasePage.Data.Select(related => related.Id));
                }
            }
        }

        var missing = toCheck.Where(candidate => !releaseIdsByArtist.ContainsKey(candidate.TidalId)).ToList();
        if (missing.Count > 0)
        {
            logger.LogWarning(
                "{Count} artists were not compared, Tidal returned nothing about them (unfollowed?): {Artists}",
                missing.Count,
                string.Join(", ", missing.Select(candidate => candidate.Artist)));
        }

        var releasesById = await ResolveReleasesAsync(releaseIdsByArtist.Values.SelectMany(ids => ids), cancellationToken)
            .ConfigureAwait(false);

        var results = toCheck
            .Where(candidate => releaseIdsByArtist.ContainsKey(candidate.TidalId))
            .Select(candidate =>
            {
                var releases = FilterReleases(releaseIdsByArtist[candidate.TidalId], releasesById)
                    .OrderByDescending(release => release.ReleaseDate);
                var missingReleases = GroupMissing(releases, collectionReleaseIds).Select(group => group.First());

                return new TidalDiscographyResult(candidate.TidalDiscographyId, candidate.Artist, [.. missingReleases]);
            })
            .ToList();

        return results;
    }

    private IEnumerable<TidalMusicRelease> FilterReleases(IEnumerable<string> releaseIds, Dictionary<string, TidalMusicRelease> releasesById) =>
        releaseIds
            .Select(id => releasesById.GetValueOrDefault(id) ?? new TidalMusicRelease { Id = id, Title = $"(release {id})" })
            .Where(release => !release.IsRecognizedCompilation)
            .Where(release => string.IsNullOrWhiteSpace(countryCode) || release.IsStreamable);

    private static IEnumerable<IGrouping<string, TidalMusicRelease>> GroupMissing(
        IEnumerable<TidalMusicRelease> releases,
        IReadOnlySet<string> collectionReleaseIds) => releases
        .GroupBy(release => release.Title.Trim(), StringComparer.OrdinalIgnoreCase)
        .Where(group => group.All(release => !collectionReleaseIds.Contains(release.Id)));

    private async Task<Dictionary<string, TidalMusicRelease>> ResolveReleasesAsync(
        IEnumerable<string> releaseIds,
        CancellationToken cancellationToken)
    {
        var releasesById = new Dictionary<string, TidalMusicRelease>(StringComparer.Ordinal);
        var distinctIds = releaseIds.Distinct(StringComparer.Ordinal).ToList();

        foreach (var chunk in distinctIds.Chunk(TidalConstants.Limits.IdFilterChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var query = TidalApiQuery.IdFilter(chunk);
            if (!string.IsNullOrWhiteSpace(countryCode))
            {
                query += $"&countryCode={Uri.EscapeDataString(countryCode)}";
            }

            var page = await client.GetAsync($"{TidalConstants.ApiPaths.Albums}?{query}", cancellationToken).ConfigureAwait(false);

            foreach (var resource in page.Data)
            {
                releasesById[resource.Id] = TidalMusicRelease.Create(resource);
            }
        }

        return releasesById;
    }

    private void WarnIfCollectionIsEmpty()
    {
        if (collectionReleaseIds.Count == 0)
        {
            logger.LogWarning("The database holds no saved releases, so every release counts as missing - run the Collection sync first");
        }
    }
}