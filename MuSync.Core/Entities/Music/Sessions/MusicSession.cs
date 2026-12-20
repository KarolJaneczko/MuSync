using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Sessions;

[Table("Music_Sessions")]
public sealed class MusicSession
{
    public int Id { get; set; }
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
}