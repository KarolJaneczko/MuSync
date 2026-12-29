using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Configuration;
using MuSync.Integrations.Tidal.Constants;

namespace MuSync.Integrations.Tidal.Services.Playlists;

public sealed class TidalPlaylistsSyncService(
    DatabaseService databaseService,
    IOptions<SyncPlaylistsSettings> syncPlaylistsSettings,
    TidalApiClientFactory clientFactory,
    ILoggerFactory loggerFactory)
{
    public async Task<string> RunAsync(CancellationToken cancellationToken)
    {
        var ignoredPlaylists = syncPlaylistsSettings.Value.ResolveIgnoredPlaylists();
        var writer = new TidalPlaylistsWriter(databaseService, loggerFactory.CreateLogger<TidalPlaylistsWriter>());

        // On a pool thread: the run starts on the UI thread, and the first use of EF Core costs about half a second.
        await Task.Run(() => writer.EnsureReadyAsync(cancellationToken), cancellationToken).ConfigureAwait(false);

        var client = clientFactory.Create();

        var library = await new TidalLibraryReader(
                client,
                loggerFactory.CreateLogger<TidalLibraryReader>(),
                ignoredPlaylists)
            .FetchLibraryAsync(cancellationToken)
            .ConfigureAwait(false);

        var (synchronizationId, summary) = await writer.WriteAsync(library, cancellationToken).ConfigureAwait(false);

        try
        {
            var combined = await new TidalCombinedPlaylistWriter(client, loggerFactory.CreateLogger<TidalCombinedPlaylistWriter>())
                .RebuildAsync(TidalConstants.GeneratedPlaylists.CombinedName, library, cancellationToken)
                .ConfigureAwait(false);

            var combinedSummary = await writer.WriteCombinedAsync(synchronizationId, combined, CancellationToken.None).ConfigureAwait(false);

            return $"{summary}{Environment.NewLine}{combinedSummary}";
        }
        catch
        {
            // The backup is saved by now, and the next run no longer sees what it changed.
            loggerFactory.CreateLogger<TidalPlaylistsSyncService>().LogInformation("{Summary}", summary);
            throw;
        }
    }
}