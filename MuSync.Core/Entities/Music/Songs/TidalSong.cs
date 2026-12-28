using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Songs;

[Table("Tidal_Songs")]
public sealed class TidalSong
{
    public int Id { get; init; }
    public int SongId { get; init; }
    public MusicSong Song { get; init; } = null!;
    public string TidalId { get; init; } = string.Empty;
    public string ResourceType { get; init; } = string.Empty;
    public string? Version { get; set; }
    public string? Isrc { get; set; }
    public bool? Explicit { get; set; }
    public double? Bpm { get; set; }
    public string? Key { get; set; }
    public string? KeyScale { get; set; }
    public string? MediaTags { get; set; }
    public string? Copyright { get; set; }
    public double? Popularity { get; set; }
    public string? Url { get; set; }
}
