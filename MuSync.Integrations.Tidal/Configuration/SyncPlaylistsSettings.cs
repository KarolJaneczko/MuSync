using MuSync.Integrations.Tidal.Constants;
using MuSync.Shared.Configuration;
using MuSync.Shared.Constants;

namespace MuSync.Integrations.Tidal.Configuration;

public sealed class SyncPlaylistsSettings : ISettings
{
    private const char NameSeparator = ';';

    public static string SectionName => $"{AppConstants.AppSettings.FunctionalitiesSectionName}:Sync_Playlists";

    public string IgnoredPlaylists { get; set; } = string.Empty;

    /// <summary>
    /// Logs every item the playlist response carried no metadata for (no title). A track that only has no
    /// artists is not listed, because it is still sent to Tidal when the combined playlist is built.
    /// </summary>
    public bool DiagnosticMode { get; set; }

    public IReadOnlySet<string> ResolveIgnoredPlaylists() => TidalConstants.GeneratedPlaylists
        .GetGeneratedPlaylistNames()
        .Concat(IgnoredPlaylists
            .Split(NameSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.Trim('"').Trim()))
        .Where(name => !string.IsNullOrWhiteSpace(name))
        .ToHashSet(StringComparer.OrdinalIgnoreCase);
}