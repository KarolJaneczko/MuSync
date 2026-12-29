using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Artists;

[Table("Tidal_Artists")]
public sealed class TidalArtist
{
    public int Id { get; init; }
    public int ArtistId { get; init; }
    public MusicArtist Artist { get; init; } = null!;
    public string TidalId { get; init; } = string.Empty;
    public int? NumberOfFollowers { get; set; }
    public string? Roles { get; set; }
    public string? ImageUrl { get; set; }
    public string? Url { get; set; }
    public DateTime? FollowedAt { get; set; }
}
