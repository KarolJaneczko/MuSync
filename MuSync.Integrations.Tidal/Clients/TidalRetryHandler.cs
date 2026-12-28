using System.Net;
using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Constants;

namespace MuSync.Integrations.Tidal.Clients;

public sealed class TidalRetryHandler(ILogger<TidalRetryHandler> logger) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        for (var attempt = 1;; attempt++)
        {
            HttpResponseMessage response;

            try
            {
                response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (request.Method == HttpMethod.Get && attempt < TidalConstants.Limits.MaxRequestAttempts)
            {
                var wait = Backoff(attempt);
                var message = ex.GetBaseException().Message;

                logger.LogWarning(
                    "Cannot reach Tidal: {Message} (path: '{Path}') - retrying in {Delay:0.#} s (attempt {Attempt}/{MaxAttempts})",
                    message,
                    request.RequestUri?.AbsolutePath,
                    wait.TotalSeconds,
                    attempt,
                    TidalConstants.Limits.MaxRequestAttempts);

                await Task.Delay(wait, cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (attempt >= TidalConstants.Limits.MaxRequestAttempts || !IsWorthRepeating(response.StatusCode))
            {
                return response;
            }

            var delay = response.Headers.RetryAfter?.Delta ?? Backoff(attempt);

            logger.Log(
                response.StatusCode is HttpStatusCode.TooManyRequests ? LogLevel.Debug : LogLevel.Warning,
                "Tidal has returned {StatusCode} (path: '{Path}') - retrying in {Delay:0.#} s (attempt {Attempt}/{MaxAttempts})",
                (int)response.StatusCode,
                request.RequestUri?.AbsolutePath,
                delay.TotalSeconds,
                attempt,
                TidalConstants.Limits.MaxRequestAttempts);

            response.Dispose();

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }
    }

    private static TimeSpan Backoff(int attempt) => TimeSpan.FromSeconds(Math.Pow(2, attempt));

    private static bool IsWorthRepeating(HttpStatusCode status) => status is HttpStatusCode.TooManyRequests || (int)status >= 500;
}