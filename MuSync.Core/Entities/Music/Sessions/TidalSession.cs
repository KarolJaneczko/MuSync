using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Extensions.Logging;

namespace MuSync.Core.Entities.Music.Sessions;

[Table("Tidal_Sessions")]
public sealed class TidalSession
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public MusicSession Session { get; set; } = null!;
    public string Functionality { get; set; } = string.Empty;
    public LogLevel Level { get; set; }
    public DateTime LoggedAt { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Exception { get; set; }
}