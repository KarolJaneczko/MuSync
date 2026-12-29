using MuSync.Integrations.Tidal.Constants;
using MuSync.Shared.Configuration;
using MuSync.Shared.Constants;

namespace MuSync.Integrations.Tidal.Configuration;

public sealed class SyncPlaylistsSettings : ISettings
{
    private const char NameSeparator = ';';

    public static string SectionName => $"{AppConstants.AppSettings.FunctionalitiesSectionName}:Sync_Playlists";

    public string IgnoredPlaylists { get; set; } = string.Empty;

    public IReadOnlySet<string> ResolveIgnoredPlaylists() => TidalConstants.GeneratedPlaylists
        .GetGeneratedPlaylistNames()
        .Concat(IgnoredPlaylists
            .Split(NameSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.Trim('"').Trim()))
        .Where(name => !string.IsNullOrWhiteSpace(name))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
}