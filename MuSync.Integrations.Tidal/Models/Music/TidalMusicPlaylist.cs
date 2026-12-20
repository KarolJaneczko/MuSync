using System.Diagnostics.CodeAnalysis;
using MuSync.Core.Entities.Music.Playlists;

namespace MuSync.Integrations.Tidal.Models.Music;

[SuppressMessage("ReSharper", "MemberCanBePrivate.Global")]
[SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global")]
public sealed class TidalMusicPlaylist
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? PlaylistType { get; set; }

    public string? AccessType { get; set; }

    public int? NumberOfItems { get; set; }

    public int? DurationSeconds { get; set; }

    public DateTimeOffset? CreatedAt { get; set; }

    public DateTimeOffset? LastModifiedAt { get; set; }

    public DateTimeOffset? AddedAt { get; set; }

    public string? Url { get; set; }

    public bool HasDetails { get; set; }

    public TidalPlaylist ToNewRow() => ApplyTo(new TidalPlaylist
    {
        TidalId = Id,
        Playlist = new MusicPlaylist { Name = Name },
    });

    public TidalPlaylist ApplyTo(TidalPlaylist row)
    {
        row.Playlist.Name = Name;
        row.Description = Description;
        row.PlaylistType = PlaylistType;
        row.AccessType = AccessType;
        row.CreatedAt = CreatedAt?.UtcDateTime;
        row.LastModifiedAt = LastModifiedAt?.UtcDateTime;
        row.AddedAt = AddedAt?.UtcDateTime;
        row.Url = Url;
        return row;
    }
}
