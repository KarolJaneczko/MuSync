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
            await writer.GetSavedReleasesAsync(cancellationToken).ConfigureAwait(false),
            loggerFactory.CreateLogger<TidalDiscographyReader>());

        var logger = loggerFactory.CreateLogger<TidalDiscographySyncService>();
        var results = new List<TidalDiscographyResult>();

        await foreach (var result in reader.ReadAsync(artists, cancellationToken).ConfigureAwait(false))
        {
            results.Add(result);

            if (result.Missing.Count > 0)
            {
                var lines = result.Missing.Count > ListedReleases ? string.Empty : ToLines(result.Missing);
                logger.LogInformation("{Artist}: {Count} not checked yet{Lines}", result.Artist, result.Missing.Count, lines);
            }

            if (result.Unavailable.Count > 0)
            {
                var lines = ToLines(result.Unavailable);
                logger.LogInformation("{Artist}: {Count} saved but no longer available on Tidal{Lines}", result.Artist, result.Unavailable.Count, lines);
            }
        }

        await writer.ApplyResultsAsync(results, cancellationToken).ConfigureAwait(false);

        var unavailable = results.SelectMany(result => result.Unavailable).DistinctBy(release => release.Id).Count();

        return $"{results.Count} of {artists.Count} artists compared with Tidal, "
               + $"{results.Count(result => result.Missing.Count > 0)} with releases not checked yet, "
               + $"{unavailable} saved releases no longer available on Tidal";
    }

    private static string ToLines(IEnumerable<TidalMusicRelease> releases) =>
        string.Concat(releases.Select(release => $"{Environment.NewLine}    {release}"));
}