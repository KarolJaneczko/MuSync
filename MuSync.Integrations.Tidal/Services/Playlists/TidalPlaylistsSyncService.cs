using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Configuration;
using MuSync.Integrations.Tidal.Services.Auth;

namespace MuSync.Integrations.Tidal.Services.Playlists;

public sealed class TidalPlaylistsSyncService(
    DatabaseService databaseService,
    IOptions<SyncPlaylistsSettings> syncPlaylistsSettings,
    TidalApiClientFactory clientFactory,
    TidalAuthService auth,
    ILoggerFactory loggerFactory)
{
    private readonly ILogger _logger = loggerFactory.CreateLogger<TidalPlaylistsSyncService>();

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var syncPlaylists = syncPlaylistsSettings.Value;
        var ignoredPlaylists = syncPlaylists.ResolveIgnoredPlaylists();

        if (ignoredPlaylists.Count > 0)
        {
            _logger.LogInformation("Ignored playlists: {IgnoredPlaylists}", string.Join(", ", ignoredPlaylists));
        }

        if (syncPlaylists.DiagnosticMode)
        {
            _logger.LogInformation("Diagnostic mode is on, unplayable items will be listed per playlist");
        }

        var writer = new TidalPlaylistsWriter(databaseService, loggerFactory.CreateLogger<TidalPlaylistsWriter>());

        // On a pool thread: the run starts on the UI thread, and the first use of EF Core costs about half a second.
        await Task.Run(() => writer.EnsureReadyAsync(cancellationToken), cancellationToken).ConfigureAwait(false);

        // Signed in here and not on the first request: the handler's sign-in runs under HttpClient.Timeout (60 s), this one
        // waits up to the 5 minutes of the browser sign-in. The token is not used, every request gets its own.
        await auth
            .AuthorizeAsync(cancellationToken)
            .ConfigureAwait(false);

        var client = clientFactory.Create();

        var library = await new TidalLibraryReader(
                client,
                loggerFactory.CreateLogger<TidalLibraryReader>(),
                ignoredPlaylists,
                syncPlaylists.DiagnosticMode)
            .FetchLibraryAsync(cancellationToken)
            .ConfigureAwait(false);

        var synchronizationId = await writer.WriteAsync(library, cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Done. Synchronization {SynchronizationId} saved", synchronizationId);
    }
}