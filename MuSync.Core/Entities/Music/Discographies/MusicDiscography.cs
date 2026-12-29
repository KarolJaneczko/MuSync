using System.ComponentModel.DataAnnotations.Schema;
using MuSync.Core.Entities.Music.Artists;

namespace MuSync.Core.Entities.Music.Discographies;

[Table("Music_Discographies")]
public sealed class MusicDiscography
{
    public int Id { get; init; }
    public int ArtistId { get; init; }
    public MusicArtist Artist { get; init; } = null!;
}
