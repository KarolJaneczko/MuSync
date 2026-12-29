using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Configuration;
using MuSync.Shared.Functionalities;

namespace MuSync.Integrations.Tidal.Services.Discographies;

public sealed class TidalDiscographySyncService(
    TidalApiClientFactory clientFactory,
    DatabaseService databaseService,
    IOptions<TidalSettings> tidalSettings,
    ILoggerFactory loggerFactory) : IDiscographyFunctionality
{
    public string Name => "Sync discography";

    public async Task<string> RunAsync(CancellationToken cancellationToken)
    {
        var writer = CreateWriter();

        var artists = await writer
            .EnsureTrackedAsync(cancellationToken)
            .ConfigureAwait(false);

        var reader = await CreateReaderAsync(writer, cancellationToken).ConfigureAwait(false);

        var results = await reader
            .ReadAsync(artists, cancellationToken)
            .ConfigureAwait(false);

        var flagged = await writer.ApplyResultsAsync(results, cancellationToken).ConfigureAwait(false);

        var counts = $"all {results.Count} artists compared with Tidal, {flagged.Count} with releases not checked yet";

        return string.Join(Environment.NewLine, [counts, .. flagged.Select(artist => $"  {artist}")]);
    }

    Task IFunctionality.RunAsync(CancellationToken cancellationToken) => RunAsync(cancellationToken);

    public Task<DiscographyBoard> GetBoardAsync(CancellationToken cancellationToken) =>
        CreateWriter().GetBoardAsync(cancellationToken);

    public Task MarkCheckedAsync(int tidalDiscographyId, CancellationToken cancellationToken) =>
        CreateWriter().MarkCheckedAsync(tidalDiscographyId, cancellationToken);

    public async Task RecheckArtistAsync(int tidalDiscographyId, CancellationToken cancellationToken)
    {
        var writer = CreateWriter();
        var logger = loggerFactory.CreateLogger<TidalDiscographySyncService>();

        var artistTidalId = await writer
            .GetArtistTidalIdAsync(tidalDiscographyId, cancellationToken)
            .ConfigureAwait(false);

        if (artistTidalId is null)
        {
            logger.LogWarning("Discography: no tracked artist behind id {TidalDiscographyId}", tidalDiscographyId);
            return;
        }

        var reader = await CreateReaderAsync(writer, cancellationToken).ConfigureAwait(false);

        var missing = await reader
            .GetMissingReleasesAsync(artistTidalId, cancellationToken)
            .ConfigureAwait(false);

        if (missing.Count == 0)
        {
            logger.LogInformation("Discography: this artist is caught up - nothing missing");
        }
        else
        {
            var missingReleases = string.Join(", ", missing.Select(release => release.ToString()));
            logger.LogInformation("Discography: still missing {MissingCount} release(s): {MissingReleases}", missing.Count, missingReleases);
        }

        await writer
            .ApplyResultsAsync([(tidalDiscographyId, missing.Count > 0)], cancellationToken)
            .ConfigureAwait(false);
    }

    private TidalDiscographyWriter CreateWriter() => new(databaseService);

    private async Task<TidalDiscographyReader> CreateReaderAsync(TidalDiscographyWriter writer, CancellationToken cancellationToken) => new(
        clientFactory.Create(),
        tidalSettings.Value.CountryCode,
        await writer.GetCollectionReleaseIdsAsync(cancellationToken).ConfigureAwait(false),
        loggerFactory.CreateLogger<TidalDiscographyReader>());
}