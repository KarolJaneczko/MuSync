using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MuSync.Integrations.Tidal.Configuration;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Exceptions;
using MuSync.Integrations.Tidal.Serialization;
using MuSync.Shared.Extensions;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MuSync.Integrations.Tidal.Services.Auth;

public sealed class TidalAuthService(
    IOptions<TidalSettings> tidalSettings,
    IHttpClientFactory httpClientFactory,
    ILogger<TidalAuthService> logger)
{
    private TidalSettings Settings => tidalSettings.Value;

    private static readonly TimeSpan LoginTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ExpiryMargin = TimeSpan.FromMinutes(1);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private TokenCache? _token;

    public async Task<string> AuthorizeAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            _token ??= LoadTokenFromDisk();

            if (_token is not null && !CoversConfiguredScopes(_token))
            {
                logger.LogInformation("The cached token was granted fewer scopes than appsettings.json asks for - signing in again");
                _token = null;
            }

            if (_token is not null && !_token.IsExpired)
            {
                return _token.AccessToken;
            }

            if (_token?.RefreshToken is { Length: > 0 } refreshToken)
            {
                try
                {
                    _token = await RequestTokenAsync(new Dictionary<string, string>
                    {
                        ["grant_type"] = "refresh_token",
                        ["refresh_token"] = refreshToken,
                        ["client_id"] = Settings.ClientId,
                    }, refreshToken, cancellationToken).ConfigureAwait(false);

                    SaveTokenToDisk(_token);
                    return _token.AccessToken;
                }
                // A 429 or 5xx says nothing about the refresh token: it fails the call and the cached token stays.
                catch (TidalApiException ex) when (ex.StatusCode is not (HttpStatusCode.TooManyRequests or >= (HttpStatusCode)500))
                {
                    _token = null;
                }
            }

            _token = await SignInAsync(cancellationToken).ConfigureAwait(false);
            SaveTokenToDisk(_token);
            return _token.AccessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    public string? GetUserId() => _token?.UserId;
        
    public bool HasScope(string scope) => string.IsNullOrWhiteSpace(_token?.Scope)
                                          || SplitScopes(_token.Scope).Contains(scope, StringComparer.OrdinalIgnoreCase);

    public void InvalidateAccessToken() => _token?.ExpiresAt = DateTimeOffset.UtcNow;

    #region Token methods

    private bool CoversConfiguredScopes(TokenCache token)
    {
        if (string.IsNullOrWhiteSpace(token.Scope))
        {
            return true;
        }

        var granted = SplitScopes(token.Scope).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return SplitScopes(Settings.Scopes).All(granted.Contains);
    }

    // The removal gate (HasScope) and the re-consent check have to read a scope list the same way.
    private static string[] SplitScopes(string scopes) =>
        scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private TokenCache? LoadTokenFromDisk()
    {
        var path = Settings.ResolveTokenCachePath();

        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var cached = JsonSerializer.Deserialize<TokenCache>(File.ReadAllText(path), JsonDefaults.Cache);
            return string.IsNullOrWhiteSpace(cached?.AccessToken) ? null : cached;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private async Task<TokenCache> SignInAsync(CancellationToken cancellationToken)
    {
        var redirectUri = new Uri(Settings.RedirectUri);
        var codeVerifier = RandomNumberGenerator.GetBytes(32).ToBase64Url();
        var codeChallenge = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)).ToBase64Url();
        var state = RandomNumberGenerator.GetBytes(16).ToBase64Url();

        var authorizeUrl = $"{TidalConstants.Auth.AuthorizeUrl}?response_type=code" +
                           $"&client_id={Uri.EscapeDataString(Settings.ClientId)}" +
                           $"&redirect_uri={Uri.EscapeDataString(Settings.RedirectUri)}" +
                           $"&scope={Uri.EscapeDataString(Settings.Scopes)}" +
                           $"&code_challenge_method=S256&code_challenge={codeChallenge}" +
                           $"&state={state}";

        using var listener = new HttpListener();
        listener.Prefixes.Add($"{redirectUri.Scheme}://{redirectUri.Host}:{redirectUri.Port}/");

        try
        {
            listener.Start();
        }
        catch (HttpListenerException ex)
        {
            throw new TidalApiException(
                $"Cannot listen on {Settings.RedirectUri} ({ex.Message}). Change the port in appsettings.json and in the Tidal dashboard.");
        }

        logger.LogWarning(
            "Sign in to Tidal in the browser, waiting up to {Minutes:0} min (cancel the run to stop waiting). If it did not open, go to: {Url}",
            LoginTimeout.TotalMinutes,
            authorizeUrl);
        OpenBrowser(authorizeUrl);

        var code = await GetAuthorizationCodeAsync(listener, state, cancellationToken).ConfigureAwait(false);

        return await RequestTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = Settings.RedirectUri,
            ["client_id"] = Settings.ClientId,
            ["code_verifier"] = codeVerifier,
        }, refreshTokenFallback: null, cancellationToken).ConfigureAwait(false);
    }

    private async Task<TokenCache> RequestTokenAsync(
        Dictionary<string, string> form,
        string? refreshTokenFallback,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, TidalConstants.Auth.TokenUrl);
        request.Content = new FormUrlEncodedContent(form);

        if (!string.IsNullOrWhiteSpace(Settings.ClientSecret))
        {
            var basic = Convert.ToBase64String(
                Encoding.UTF8.GetBytes($"{Settings.ClientId}:{Settings.ClientSecret}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        }

        using var httpClient = httpClientFactory.CreateClient(TidalConstants.AuthHttpClientName);
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            throw TidalApiException.FromResponse("Requesting an OAuth token", response.StatusCode, body);
        }

        var token = JsonSerializer.Deserialize<TokenResponse>(body, JsonDefaults.Cache)
                    ?? throw new TidalApiException("Empty response body from the token endpoint.");

        if (string.IsNullOrWhiteSpace(token.AccessToken))
        {
            throw new TidalApiException("Response from the token endpoint has no access_token.");
        }

        return new TokenCache
        {
            AccessToken = token.AccessToken,
            RefreshToken = string.IsNullOrWhiteSpace(token.RefreshToken) ? refreshTokenFallback : token.RefreshToken,
            ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn > 0 ? token.ExpiresIn : 3600),
            Scope = token.Scope,
            UserId = token.UserId is { ValueKind: JsonValueKind.String or JsonValueKind.Number } id
                ? id.ToString()
                : null,
        };
    }

    private void SaveTokenToDisk(TokenCache token)
    {
        var path = Settings.ResolveTokenCachePath();

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(token, JsonDefaults.Cache));
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Cannot save the token to {Path}", path);
        }
    }

    #endregion Token methods

    #region Authorization code methods

    private static async Task<string> GetAuthorizationCodeAsync(
        HttpListener listener,
        string expectedState,
        CancellationToken cancellationToken)
    {
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(LoginTimeout);

        await using var registration = timeoutSource.Token.Register(() =>
        {
            try
            {
                listener.Stop();
            }
            catch (ObjectDisposedException)
            {
                // Listener already closed - nothing to do.
            }
        });

        while (true)
        {
            HttpListenerContext context;

            try
            {
                context = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception) when (timeoutSource.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException($"Signing in the browser was not completed within {LoginTimeout.TotalMinutes:0} minutes.");
            }

            var query = context.Request.QueryString;
            var code = query["code"];
            var error = query["error"];

            if (code is null && error is null)
            {
                WriteBrowserResponse(context, HttpStatusCode.NotFound, "Waiting for the Tidal redirect...");
                continue;
            }

            if (error is not null)
            {
                WriteBrowserResponse(context, HttpStatusCode.BadRequest, $"Sign-in rejected: {error}");
                throw new TidalApiException($"Tidal rejected the sign-in: {error}. {query["error_description"]}");
            }

            if (!string.Equals(query["state"], expectedState, StringComparison.Ordinal))
            {
                WriteBrowserResponse(context, HttpStatusCode.BadRequest, "Invalid state parameter.");
                throw new TidalApiException("Invalid state parameter in the Tidal response.");
            }

            WriteBrowserResponse(context, HttpStatusCode.OK, "Signed in to Tidal. You can close this tab.");
            return code!;
        }
    }

    private static void WriteBrowserResponse(
        HttpListenerContext context,
        HttpStatusCode statusCode,
        string message)
    {
        try
        {
            var html = "<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>MuSync</title></head>" +
                       $"<body style=\"font-family:sans-serif\"><p>{WebUtility.HtmlEncode(message)}</p></body></html>";
            var buffer = Encoding.UTF8.GetBytes(html);

            context.Response.StatusCode = (int)statusCode;
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.ContentLength64 = buffer.Length;
            context.Response.OutputStream.Write(buffer, 0, buffer.Length);
            context.Response.Close();
        }
        catch (HttpListenerException)
        {
            // Browser disconnected - the authorization code is already read.
        }
    }

    private void OpenBrowser(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Open the link manually, the browser could not be started");
        }
    }

    #endregion Authorization code methods

    #region Private classes

    private sealed class TokenCache
    {
        public string AccessToken { get; init; } = string.Empty;

        public string? RefreshToken { get; init; }

        public DateTimeOffset ExpiresAt { get; set; }

        public string? Scope { get; init; }

        public string? UserId { get; init; }

        [JsonIgnore] public bool IsExpired => DateTimeOffset.UtcNow + ExpiryMargin >= ExpiresAt;
    }

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")] public string AccessToken { get; init; } = string.Empty;

        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; init; }

        [JsonPropertyName("expires_in")] public int ExpiresIn { get; init; }

        [JsonPropertyName("scope")] public string? Scope { get; init; }

        [JsonPropertyName("user_id")] public JsonElement? UserId { get; init; }
    }

    #endregion Private classes
}