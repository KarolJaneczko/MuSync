using Microsoft.Extensions.Logging;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Configuration;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Services.Auth;

namespace MuSync.Integrations.Tidal.Services.Collection;

public sealed class TidalCollectionSyncService(
    TidalApiClientFactory clientFactory,
    TidalAuthService auth,
    DatabaseService databaseService,
    ILoggerFactory loggerFactory)
{
    public async Task<string> RunAsync(CancellationToken cancellationToken)
    {
        await RequireCollectionWriteAsync(cancellationToken).ConfigureAwait(false);

        var client = clientFactory.Create();

        var releases = await new TidalCollectionReader(client, loggerFactory.CreateLogger<TidalCollectionReader>())
            .ReadAsync(cancellationToken)
            .ConfigureAwait(false);

        var summary = await new TidalCollectionWriter(databaseService)
            .WriteAsync(releases, cancellationToken)
            .ConfigureAwait(false);

        // Only after the save, which throws when it fails: nothing leaves Tidal before the database has it.
        try
        {
            await new TidalCollectionRemovalWriter(client)
                .RemoveAsync(releases, cancellationToken)
                .ConfigureAwait(false);
        }
        catch
        {
            loggerFactory.CreateLogger<TidalCollectionSyncService>().LogInformation("{Summary}", summary);
            throw;
        }

        return $"{summary}, {releases.Count} removed from Tidal";
    }

    private async Task RequireCollectionWriteAsync(CancellationToken cancellationToken)
    {
        await auth.AuthorizeAsync(cancellationToken).ConfigureAwait(false);

        if (!auth.HasScope(TidalConstants.Scopes.CollectionWrite))
        {
            throw new InvalidOperationException(
                $"Removing the saved collection from Tidal needs the '{TidalConstants.Scopes.CollectionWrite}' scope, and the Tidal token does not have it. " +
                $"Add it to \"{TidalSettings.SectionName}:Scopes\", enable it for the app at developer.tidal.com, and run again - the app signs in once more to ask for it.");
        }
    }
}