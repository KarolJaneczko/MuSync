using System.ComponentModel.DataAnnotations.Schema;
using MuSync.Core.Entities.Music.Artists;

namespace MuSync.Core.Entities.Music.Discographies;

[Table("Music_Discographies")]
public sealed class MusicDiscography
{
    public int Id { get; set; }
    public int ArtistId { get; set; }
    public MusicArtist Artist { get; set; } = null!;
}
