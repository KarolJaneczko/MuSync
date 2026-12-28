using System.ComponentModel.DataAnnotations.Schema;
using MuSync.Core.Entities.Music.Songs;

namespace MuSync.Core.Entities.Music.Playlists;

[Table("Music_PlaylistSongs")]
public sealed class MusicPlaylistSong
{
    public int Id { get; init; }
    public int PlaylistId { get; init; }
    public MusicPlaylist Playlist { get; init; } = null!;
    public int SongId { get; init; }
    public MusicSong Song { get; init; } = null!;
    public int Position { get; set; }
    public DateTime? AddedAt { get; set; }
}
