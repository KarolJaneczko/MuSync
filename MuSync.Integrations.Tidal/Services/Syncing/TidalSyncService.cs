using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Services.Artists;
using MuSync.Integrations.Tidal.Services.Auth;
using MuSync.Integrations.Tidal.Services.Collection;
using MuSync.Integrations.Tidal.Services.Discographies;
using MuSync.Integrations.Tidal.Services.Playlists;
using MuSync.Shared.Functionalities;

namespace MuSync.Integrations.Tidal.Services.Syncing;

public sealed class TidalSyncService(
    TidalArtistsSyncService artists,
    TidalCollectionSyncService collection,
    TidalPlaylistsSyncService playlists,
    TidalDiscographySyncService discography,
    TidalAuthService auth,
    ILogger<TidalSyncService> logger) : IFunctionality
{
    public string Group => FunctionalityGroups.Syncing;
    public string Name => "Synchronization";

    // Discography goes last: it reads what the artists and collection syncs have just saved.
    public IReadOnlyList<FunctionalityOption> Options { get; } =
    [
        new("Artists", artists.RunAsync),
        new("Collection", collection.RunAsync),
        new("Playlists", playlists.RunAsync),
        new("Discography", discography.RunAsync) { IsSelected = false },
    ];

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        foreach (var option in Options.Where(option => option.IsSelected))
        {
            using var scope = logger.BeginScope(option.Name);

            try
            {
                // Signed in here and not on the first request: the handler's sign-in runs under HttpClient.Timeout (60 s), this one
                // waits up to the 5 minutes of the browser sign-in. The token is not used, every request gets its own.
                await auth.AuthorizeAsync(cancellationToken).ConfigureAwait(false);

                var summary = await option.RunAsync(cancellationToken).ConfigureAwait(false);
                logger.LogInformation("{Summary}", summary);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Error");
            }
        }
    }
}
