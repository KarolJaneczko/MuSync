using Microsoft.Extensions.Logging;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Exceptions;
using MuSync.Integrations.Tidal.Models.Api;
using MuSync.Integrations.Tidal.Serialization;

namespace MuSync.Integrations.Tidal.Clients;

public sealed class TidalApiClient(
    HttpClient httpClient,
    ILogger logger)
{
    public async IAsyncEnumerable<TidalApiDocument> GetAllPagesAsync(
        string? pathAndQuery,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var next = pathAndQuery;
        var pages = 0;

        while (!string.IsNullOrWhiteSpace(next))
        {
            var page = await GetAsync(next, cancellationToken).ConfigureAwait(false);
            yield return page;

            next = page.Links?.Next;
            if (++pages < TidalConstants.Limits.MaxPages)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(next))
            {
                logger.LogWarning("Stopped paging after {MaxPages} pages for {Path} - data may be incomplete", TidalConstants.Limits.MaxPages,
                    pathAndQuery);
            }

            break;
        }
    }

    public Task<TidalApiDocument> GetAsync(string pathAndQuery, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Get, pathAndQuery, payload: null, cancellationToken);

    public Task<TidalApiDocument> PostAsync(string pathAndQuery, object payload, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Post, pathAndQuery, payload, cancellationToken);

    public Task DeleteAsync(string pathAndQuery, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Delete, pathAndQuery, payload: null, cancellationToken);

    public Task DeleteAsync(string pathAndQuery, object payload, CancellationToken cancellationToken) =>
        SendAsync(HttpMethod.Delete, pathAndQuery, payload, cancellationToken);

    private async Task<TidalApiDocument> SendAsync(
        HttpMethod method,
        string pathAndQuery,
        object? payload,
        CancellationToken cancellationToken)
    {
        var url = ToAbsoluteUrl(pathAndQuery);

        using var request = new HttpRequestMessage(method, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(TidalConstants.ApiMediaType));

        if (payload is not null)
        {
            request.Content = new StringContent(
                JsonSerializer.Serialize(payload, JsonDefaults.ApiWrite),
                Encoding.UTF8,
                TidalConstants.ApiMediaType);
        }

        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        return response.IsSuccessStatusCode
            ? ReadDocument(url, body)
            : throw TidalApiException.FromResponse($"{method.Method} {url}", response.StatusCode, body);
    }

    private static TidalApiDocument ReadDocument(string url, string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new TidalApiDocument();
        }

        try
        {
            return JsonSerializer.Deserialize<TidalApiDocument>(json, JsonDefaults.Api) ?? new TidalApiDocument();
        }
        catch (JsonException ex)
        {
            throw new TidalApiException($"Cannot read the response from {url}: {ex.Message}");
        }
    }

    private static string ToAbsoluteUrl(string pathAndQuery)
    {
        if (pathAndQuery.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            return pathAndQuery;
        }

        var relative = pathAndQuery.TrimStart('/');
        if (relative.StartsWith("v2/", StringComparison.OrdinalIgnoreCase))
        {
            relative = relative[3..];
        }

        return $"{TidalConstants.ApiBaseUrl}/{relative}";
    }
}