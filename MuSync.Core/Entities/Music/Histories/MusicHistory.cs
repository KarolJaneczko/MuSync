using System.ComponentModel.DataAnnotations.Schema;
using MuSync.Core.Entities.Music.Playlists;
using MuSync.Core.Entities.Music.Songs;
using MuSync.Core.Entities.Synchronizations;
using MuSync.Core.Enums;

namespace MuSync.Core.Entities.Music.Histories;

[Table("Music_Histories")]
public sealed class MusicHistory
{
    public int Id { get; set; }
    public int SynchronizationId { get; set; }
    public Synchronization Synchronization { get; set; } = null!;
    public int PlaylistId { get; set; }
    public MusicPlaylist Playlist { get; set; } = null!;
    public int? SongId { get; set; }
    public MusicSong? Song { get; set; }
    public MusicHistoryType Type { get; set; }
}
