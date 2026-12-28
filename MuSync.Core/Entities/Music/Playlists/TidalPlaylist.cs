using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Playlists;

[Table("Tidal_Playlists")]
public sealed class TidalPlaylist
{
    public int Id { get; init; }
    public int PlaylistId { get; init; }
    public MusicPlaylist Playlist { get; init; } = null!;
    public string TidalId { get; init; } = string.Empty;
    public string? Description { get; set; }
    public string? PlaylistType { get; set; }
    public string? AccessType { get; set; }
    public DateTime? CreatedAt { get; set; }
    public DateTime? LastModifiedAt { get; set; }
    public DateTime? AddedAt { get; set; }
    public string? Url { get; set; }
    public DateTime? DeletedAt { get; set; }
}
