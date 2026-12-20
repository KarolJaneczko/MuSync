namespace MuSync.Integrations.Tidal.Models.Music;

public sealed class TidalLibrary
{
    public DateTimeOffset FetchedAt { get; set; } = DateTimeOffset.Now;

    public HashSet<string> IgnoredPlaylistIds { get; } = new(StringComparer.Ordinal);

    public List<TidalMusicPlaylistWithSongs> Playlists { get; set; } = [];
}
