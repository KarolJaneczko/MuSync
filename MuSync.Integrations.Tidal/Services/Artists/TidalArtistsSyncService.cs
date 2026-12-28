using Microsoft.Extensions.Logging;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Clients;

namespace MuSync.Integrations.Tidal.Services.Artists;

public sealed class TidalArtistsSyncService(
    TidalApiClientFactory clientFactory,
    DatabaseService databaseService,
    ILoggerFactory loggerFactory)
{
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var (followed, readWholeCollection) =
            await new TidalArtistsReader(clientFactory.Create(), loggerFactory.CreateLogger<TidalArtistsReader>())
                .ReadAsync(cancellationToken)
                .ConfigureAwait(false);

        await new TidalArtistsWriter(databaseService, loggerFactory.CreateLogger<TidalArtistsWriter>())
            .WriteAsync(followed, readWholeCollection, cancellationToken)
            .ConfigureAwait(false);
    }
}