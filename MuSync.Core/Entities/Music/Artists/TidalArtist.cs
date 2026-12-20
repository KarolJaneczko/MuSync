using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Artists;

[Table("Tidal_Artists")]
public sealed class TidalArtist
{
    public int Id { get; set; }
    public int ArtistId { get; set; }
    public MusicArtist Artist { get; set; } = null!;
    public string TidalId { get; set; } = string.Empty;
    public int? NumberOfFollowers { get; set; }
    public string? Roles { get; set; }
    public string? ImageUrl { get; set; }
    public string? Url { get; set; }
    public DateTime? FollowedAt { get; set; }
}
