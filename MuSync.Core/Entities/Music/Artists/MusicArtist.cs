using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Artists;

[Table("Music_Artists")]
public sealed class MusicArtist
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}