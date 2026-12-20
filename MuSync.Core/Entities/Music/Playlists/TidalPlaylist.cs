using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Playlists;

[Table("Tidal_Playlists")]
public sealed class TidalPlaylist
{
    public int Id { get; set; }
    public int PlaylistId { get; set; }
    public MusicPlaylist Playlist { get; set; } = null!;
    public string TidalId { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? PlaylistType { get; set; }
    public string? AccessType { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? LastModifiedAt { get; set; }
    public DateTime? AddedAt { get; set; }
    public string? Url { get; set; }
    public DateTime? DeletedAt { get; set; }
}
