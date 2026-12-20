using Microsoft.Extensions.Logging;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Shared.Functionalities;

namespace MuSync.Integrations.Tidal.Services.Artists;

public sealed class TidalArtistsSyncService(
    TidalApiClientFactory clientFactory,
    DatabaseService databaseService,
    ILoggerFactory loggerFactory) : IFunctionality
{
    public string Group => FunctionalityGroups.Syncing;
    public string Name => "Sync followed artists";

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