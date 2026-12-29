using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Criticals;

[Table("App_Criticals")]
public sealed class Critical
{
    public int Id { get; init; }
    public DateTime LoggedAt { get; init; }
    public string Source { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string? Exception { get; init; }
}