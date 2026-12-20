using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Constants;

namespace MuSync.Integrations.Tidal.Clients;

public sealed class TidalApiClientFactory(
    IHttpClientFactory httpClientFactory,
    ILoggerFactory loggerFactory)
{
    public TidalApiClient Create() => new(
        httpClientFactory.CreateClient(TidalConstants.HttpClientName),
        loggerFactory.CreateLogger<TidalApiClient>());
}