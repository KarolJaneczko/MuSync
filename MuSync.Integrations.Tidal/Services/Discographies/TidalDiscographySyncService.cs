using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Configuration;
using MuSync.Integrations.Tidal.Models.Music;

namespace MuSync.Integrations.Tidal.Services.Discographies;

public sealed class TidalDiscographySyncService(
    TidalApiClientFactory clientFactory,
    DatabaseService databaseService,
    IOptions<TidalSettings> tidalSettings,
    ILoggerFactory loggerFactory)
{
    private const int ListedReleases = 10;

    public async Task<string> RunAsync(CancellationToken cancellationToken)
    {
        var writer = new TidalDiscographyWriter(databaseService);

        var artists = await writer
            .EnsureTrackedAsync(cancellationToken)
            .ConfigureAwait(false);

        var reader = new TidalDiscographyReader(
            clientFactory.Create(),
            tidalSettings.Value.CountryCode,
            await writer.GetCollectionReleaseIdsAsync(cancellationToken).ConfigureAwait(false),
            loggerFactory.CreateLogger<TidalDiscographyReader>());

        var results = await reader
            .ReadAsync(artists, cancellationToken)
            .ConfigureAwait(false);

        await writer.ApplyResultsAsync(results, cancellationToken).ConfigureAwait(false);

        var behind = results
            .Where(result => result.Missing.Count > 0)
            .OrderBy(result => result.Artist, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        var counts = $"{results.Count} of {artists.Count} artists compared with Tidal, {behind.Count} with releases not checked yet";

        return string.Join(Environment.NewLine, [counts, .. behind.SelectMany(Describe)]);
    }

    private static IEnumerable<string> Describe(TidalDiscographyResult result)
    {
        var count = $"  {result.Artist}: {result.Missing.Count} not checked yet";

        return result.Missing.Count > ListedReleases
            ? [count]
            : [count, .. result.Missing.Select(release => $"    {release}")];
    }
}