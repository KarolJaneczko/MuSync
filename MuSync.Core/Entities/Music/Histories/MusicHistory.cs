using System.ComponentModel.DataAnnotations.Schema;
using MuSync.Core.Entities.Music.Playlists;
using MuSync.Core.Entities.Music.Songs;
using MuSync.Core.Entities.Synchronizations;
using MuSync.Core.Enums;

namespace MuSync.Core.Entities.Music.Histories;

[Table("Music_Histories")]
public sealed class MusicHistory
{
    public int Id { get; init; }
    public int SynchronizationId { get; init; }
    public Synchronization Synchronization { get; init; } = null!;
    public int PlaylistId { get; init; }
    public MusicPlaylist Playlist { get; init; } = null!;
    public int? SongId { get; init; }
    public MusicSong? Song { get; init; }
    public MusicHistoryType Type { get; init; }
}
