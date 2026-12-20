using System.ComponentModel.DataAnnotations.Schema;
using MuSync.Core.Entities.Music.Songs;

namespace MuSync.Core.Entities.Music.Playlists;

[Table("Music_PlaylistSongs")]
public sealed class MusicPlaylistSong
{
    public int Id { get; set; }
    public int PlaylistId { get; set; }
    public MusicPlaylist Playlist { get; set; } = null!;
    public int SongId { get; set; }
    public MusicSong Song { get; set; } = null!;
    public int Position { get; set; }
    public DateTime? AddedAt { get; set; }
}
