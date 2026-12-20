using System.Diagnostics.CodeAnalysis;
using MuSync.Shared.Configuration;
using MuSync.Shared.Constants;

namespace MuSync.Integrations.Tidal.Configuration;

[SuppressMessage("ReSharper", "AutoPropertyCanBeMadeGetOnly.Global")]
[SuppressMessage("ReSharper", "MemberCanBePrivate.Global")]
public sealed class TidalSettings : ISettings
{
    public static string SectionName => $"{AppConstants.AppSettings.IntegrationsSectionName}:Tidal";

    private const string DefaultTokenCacheFile = "MuSync-Token-Tidal.json";
    private const string DefaultScopes = "user.read collection.read playlists.read";
    private const string DefaultCountryCode = "PL";

    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = "http://localhost:8888/callback";
    public string TokenCacheFile { get; set; } = DefaultTokenCacheFile;
    public string Scopes { get; set; } = DefaultScopes;
    public string? CountryCode { get; set; } = DefaultCountryCode;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(ClientId))
        {
            throw new InvalidOperationException(
                $"No ClientId. Fill the \"{SectionName}\" section in appsettings.json with app data from developer.tidal.com.");
        }

        if (string.IsNullOrWhiteSpace(Scopes))
        {
            throw new InvalidOperationException($"No Scopes. Fill the \"{SectionName}\" section in appsettings.json, eg. \"{DefaultScopes}\".");
        }

        if (!Uri.TryCreate(RedirectUri, UriKind.Absolute, out var redirect))
        {
            throw new InvalidOperationException($"RedirectUri \"{RedirectUri}\" is not a valid URL.");
        }

        if (!redirect.IsLoopback)
        {
            throw new InvalidOperationException(
                "RedirectUri must point to localhost (eg. http://localhost:8888/callback), because the application listens for the response locally.");
        }
    }

    public string ResolveTokenCachePath()
    {
        var file = string.IsNullOrWhiteSpace(TokenCacheFile) ? DefaultTokenCacheFile : TokenCacheFile;
        if (Path.IsPathRooted(file))
        {
            return file;
        }

        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppConstants.AppName);

        return Path.Combine(directory, file);
    }
}