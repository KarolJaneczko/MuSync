using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Configuration;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Services.Auth;
using MuSync.Shared.Functionalities;

namespace MuSync.Integrations.Tidal.Services.Collection;

public sealed class TidalCollectionSyncService(
    TidalApiClientFactory clientFactory,
    TidalAuthService auth,
    DatabaseService databaseService,
    IOptions<SyncCollectionSettings> syncCollectionSettings,
    ILoggerFactory loggerFactory) : IFunctionality
{
    public string Group => FunctionalityGroups.Syncing;
    public string Name => "Sync collection";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var removeFromTidal = syncCollectionSettings.Value.RemoveFromTidalCollection;

        if (removeFromTidal)
        {
            await RequireCollectionWriteAsync(cancellationToken).ConfigureAwait(false);
        }

        var client = clientFactory.Create();

        var releases = await new TidalCollectionReader(client, loggerFactory.CreateLogger<TidalCollectionReader>())
            .ReadAsync(cancellationToken)
            .ConfigureAwait(false);

        await new TidalCollectionWriter(databaseService, loggerFactory.CreateLogger<TidalCollectionWriter>())
            .WriteAsync(releases, overwriteStored: removeFromTidal, cancellationToken)
            .ConfigureAwait(false);

        if (removeFromTidal)
        {
            await new TidalCollectionRemovalWriter(client, loggerFactory.CreateLogger<TidalCollectionRemovalWriter>())
                .RemoveAsync(releases, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task RequireCollectionWriteAsync(CancellationToken cancellationToken)
    {
        await auth.AuthorizeAsync(cancellationToken).ConfigureAwait(false);

        if (!auth.HasScope(TidalConstants.Scopes.CollectionWrite))
        {
            throw new InvalidOperationException(
                $"RemoveFromTidalCollection needs the '{TidalConstants.Scopes.CollectionWrite}' scope, and the Tidal token does not have it. " +
                $"Add it to \"{TidalSettings.SectionName}:Scopes\", enable it for the app at developer.tidal.com, and run again - the app signs in once more to ask for it.");
        }
    }
}