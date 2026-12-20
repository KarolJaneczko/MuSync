using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Songs;

[Table("Tidal_Songs")]
public sealed class TidalSong
{
    public int Id { get; set; }
    public int SongId { get; set; }
    public MusicSong Song { get; set; } = null!;
    public string TidalId { get; set; } = string.Empty;
    public string ResourceType { get; set; } = string.Empty;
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
