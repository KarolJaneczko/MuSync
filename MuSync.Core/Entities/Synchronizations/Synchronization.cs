using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Synchronizations;

[Table("App_Synchronizations")]
public sealed class Synchronization
{
    public int Id { get; set; }
    public DateTime FetchedAt { get; set; }
}
