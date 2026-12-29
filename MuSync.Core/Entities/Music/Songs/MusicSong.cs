using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Songs;

[Table("Music_Songs")]
public sealed class MusicSong
{
    public int Id { get; init; }
    public string Title { get; set; } = string.Empty;
    public string Artists { get; set; } = string.Empty;
    public string? Album { get; set; }
    public int? DurationSeconds { get; set; }
}
