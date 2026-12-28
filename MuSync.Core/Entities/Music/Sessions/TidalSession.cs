using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.Extensions.Logging;

namespace MuSync.Core.Entities.Music.Sessions;

[Table("Tidal_Sessions")]
public sealed class TidalSession
{
    public int Id { get; init; }
    public int SessionId { get; init; }
    public MusicSession Session { get; init; } = null!;
    public string Functionality { get; init; } = string.Empty;
    public LogLevel Level { get; init; }
    public DateTime LoggedAt { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? Exception { get; init; }
}