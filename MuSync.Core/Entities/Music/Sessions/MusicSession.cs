using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Sessions;

[Table("Music_Sessions")]
public sealed class MusicSession
{
    public int Id { get; init; }
    public DateTime StartedAt { get; init; }
    public DateTime? FinishedAt { get; init; }
}