using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Releases;

[Table("Tidal_Releases")]
public sealed class TidalRelease
{
    public const char ArtistIdSeparator = ',';

    public int Id { get; set; }
    public int ReleaseId { get; set; }
    public MusicRelease Release { get; set; } = null!;
    public string TidalId { get; set; } = string.Empty;
    public string TidalArtists { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public DateTime? AddedAt { get; set; }
}