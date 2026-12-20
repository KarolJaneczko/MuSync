using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Criticals;

[Table("App_Criticals")]
public sealed class Critical
{
    public int Id { get; set; }
    public DateTime LoggedAt { get; set; }
    public string Source { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string? Exception { get; set; }
}