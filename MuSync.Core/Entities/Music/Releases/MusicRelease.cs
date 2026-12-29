using System.ComponentModel.DataAnnotations.Schema;
using MuSync.Core.Enums;

namespace MuSync.Core.Entities.Music.Releases;

[Table("Music_Releases")]
public sealed class MusicRelease
{
    public int Id { get; init; }
    public string Title { get; set; } = string.Empty;
    public string Artists { get; set; } = string.Empty;
    public MusicReleaseType? ReleaseType { get; set; }
    public DateOnly? ReleaseDate { get; set; }
    public int? NumberOfTracks { get; set; }
    public int? DurationSeconds { get; set; }
}