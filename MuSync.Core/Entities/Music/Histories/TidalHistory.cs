using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Histories;

[Table("Tidal_Histories")]
public sealed class TidalHistory
{
    public const char IdSeparator = ',';

    public int Id { get; init; }
    public int HistoryId { get; init; }
    public MusicHistory History { get; init; } = null!;
    public string? Field { get; init; }
    public string? OldValue { get; init; }
    public string? NewValue { get; init; }
}
