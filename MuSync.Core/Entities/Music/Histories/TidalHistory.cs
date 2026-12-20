using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Histories;

[Table("Tidal_Histories")]
public sealed class TidalHistory
{
    public const char IdSeparator = ',';

    public int Id { get; set; }
    public int HistoryId { get; set; }
    public MusicHistory History { get; set; } = null!;
    public string? Field { get; set; }
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
}
