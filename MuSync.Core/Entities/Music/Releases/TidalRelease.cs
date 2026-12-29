using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Releases;

[Table("Tidal_Releases")]
public sealed class TidalRelease
{
    public const char ArtistIdSeparator = ',';

    public int Id { get; init; }
    public int ReleaseId { get; init; }
    public MusicRelease Release { get; init; } = null!;
    public string TidalId { get; init; } = string.Empty;
    public string TidalArtists { get; set; } = string.Empty;
    public string? Barcode { get; set; }
    public DateTime? AddedAt { get; set; }
}