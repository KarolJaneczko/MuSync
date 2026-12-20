using Microsoft.Extensions.DependencyInjection;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Configuration;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Services.Artists;
using MuSync.Integrations.Tidal.Services.Auth;
using MuSync.Integrations.Tidal.Services.Collection;
using MuSync.Integrations.Tidal.Services.Discographies;
using MuSync.Integrations.Tidal.Services.Playlists;
using MuSync.Shared.Extensions;
using MuSync.Shared.Functionalities;

namespace MuSync.Integrations.Tidal.Extensions;

public static class ServiceCollectionExtensions
{
    private static readonly TimeSpan HttpTimeout = TimeSpan.FromSeconds(60);

    public static void AddTidalIntegration(this IServiceCollection services)
    {
        services.AddSettings<TidalSettings>();
        services.AddSettings<SyncPlaylistsSettings>();
        services.AddSettings<SyncCollectionSettings>();

        services.AddHttpClient(TidalConstants.AuthHttpClientName, client => client.Timeout = HttpTimeout);
        services.AddSingleton<TidalAuthService>();

        services.AddTransient<TidalRetryHandler>();
        services.AddTransient<TidalAuthHandler>();

        services.AddHttpClient(TidalConstants.HttpClientName, client => client.Timeout = HttpTimeout)
            .AddHttpMessageHandler<TidalRetryHandler>()
            .AddHttpMessageHandler<TidalAuthHandler>();

        services.AddSingleton<TidalApiClientFactory>();

        services.AddSingleton<IFunctionality, TidalPlaylistsSyncService>();
        services.AddSingleton<IFunctionality, TidalArtistsSyncService>();
        services.AddSingleton<IFunctionality, TidalDiscographySyncService>();
        services.AddSingleton<IFunctionality, TidalCollectionSyncService>();
    }
}