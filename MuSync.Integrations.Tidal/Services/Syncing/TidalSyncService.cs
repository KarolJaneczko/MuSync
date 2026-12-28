using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Services.Artists;
using MuSync.Integrations.Tidal.Services.Collection;
using MuSync.Integrations.Tidal.Services.Discographies;
using MuSync.Integrations.Tidal.Services.Playlists;
using MuSync.Shared.Functionalities;

namespace MuSync.Integrations.Tidal.Services.Syncing;

public sealed class TidalSyncService(
    TidalPlaylistsSyncService playlists,
    TidalArtistsSyncService artists,
    TidalCollectionSyncService collection,
    TidalDiscographySyncService discography,
    ILogger<TidalSyncService> logger) : IFunctionality
{
    public string Group => FunctionalityGroups.Syncing;
    public string Name => "Synchronization";

    // Discography goes last: it reads what the artists and collection syncs have just saved.
    public IReadOnlyList<FunctionalityOption> Options { get; } =
    [
        new("Playlists", playlists.RunAsync),
        new("Artists", artists.RunAsync),
        new("Collection", collection.RunAsync),
        collection.RemoveFromTidal,
        new("Discography", discography.RunAsync) { IsSelected = false },
    ];

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        foreach (var option in Options.Where(option => option.IsSelected))
        {
            using var scope = logger.BeginScope(option.Name);

            try
            {
                await option.RunAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Error");
            }
        }
    }
}
