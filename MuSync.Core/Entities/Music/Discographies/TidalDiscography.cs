using System.ComponentModel.DataAnnotations.Schema;
using MuSync.Core.Entities.Music.Artists;

namespace MuSync.Core.Entities.Music.Discographies;

[Table("Tidal_Discographies")]
public sealed class TidalDiscography
{
    public int Id { get; init; }
    public int DiscographyId { get; init; }
    public MusicDiscography Discography { get; init; } = null!;
    public int TidalArtistId { get; init; }
    public TidalArtist TidalArtist { get; init; } = null!;
    public bool IsChecked { get; init; }
    public bool? IsUpdated { get; set; }
}
