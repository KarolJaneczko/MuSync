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
    public async Task<List<(int TidalDiscographyId, bool HasNewMaterial)>> ReadAsync(
        IReadOnlyList<(string TidalId, int TidalDiscographyId)> toCheck,
        CancellationToken cancellationToken)
    {
        if (toCheck.Count == 0)
        {
            return [];
        }

        WarnIfCollectionIsEmpty();

        var candidateTidalIds = toCheck.Select(candidate => candidate.TidalId).ToHashSet(StringComparer.Ordinal);
        var releaseIdsByArtist = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        logger.LogInformation("Fetching releases for {ArtistCount} checked artists...", toCheck.Count);

        const string path = $"{TidalConstants.ApiPaths.CollectionArtists}?include=items,items.albums";

        await foreach (var page in client.GetAllPagesAsync(path, cancellationToken).ConfigureAwait(false))
        {
            var included = page.IncludedByKey();

            foreach (var identifier in page.Data.Where(identifier =>
                         identifier.Type == TidalConstants.ResourceTypes.Artists && candidateTidalIds.Contains(identifier.Id)))
            {
                var resource = included.GetValueOrDefault(identifier.SelfKey);
                var releaseIds = releaseIdsByArtist[identifier.Id] = [];

                releaseIds.AddRange(resource?.RelatedIdentifiers("albums").Select(related => related.Id) ?? []);

                var next = resource?.Relationships.GetValueOrDefault("albums")?.Links?.Next;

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
                "Discography: {Count} checked artists were not found in the followed-artists collection (unfollowed?): {Ids}",
                missing.Count,
                string.Join(", ", missing.Select(candidate => candidate.TidalId)));
        }

        var releasesById = await ResolveReleasesAsync(releaseIdsByArtist.Values.SelectMany(ids => ids), cancellationToken)
            .ConfigureAwait(false);

        var results = toCheck
            .Select(candidate =>
            {
                var releases = FilterReleases(releaseIdsByArtist.GetValueOrDefault(candidate.TidalId) ?? [], releasesById);
                var hasNewMaterial = GroupMissing(releases, collectionReleaseIds).Any();

                return (candidate.TidalDiscographyId, HasNewMaterial: hasNewMaterial);
            })
            .ToList();

        logger.LogInformation(
            "Discography: {CheckedCount} artists checked, {UpdatedCount} with new material",
            results.Count,
            results.Count(result => result.HasNewMaterial));

        return results;
    }

    public async Task<List<TidalMusicRelease>> GetMissingReleasesAsync(string artistTidalId, CancellationToken cancellationToken)
    {
        WarnIfCollectionIsEmpty();

        var releaseIds = new List<string>();
        var path = TidalApiQuery.Path(TidalConstants.ApiPaths.ArtistAlbumsFormat, artistTidalId);

        await foreach (var page in client.GetAllPagesAsync(path, cancellationToken).ConfigureAwait(false))
        {
            releaseIds.AddRange(page.Data.Select(identifier => identifier.Id));
        }

        var releasesById = await ResolveReleasesAsync(releaseIds, cancellationToken).ConfigureAwait(false);

        var releases = FilterReleases(releaseIds, releasesById);

        return [.. GroupMissing(releases, collectionReleaseIds).Select(group => group.First())];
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
            logger.LogWarning("Discography: the database holds no saved releases, so every release counts as missing - run Sync collection first");
        }
    }
}