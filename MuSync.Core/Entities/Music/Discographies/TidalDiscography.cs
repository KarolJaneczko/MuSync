using System.ComponentModel.DataAnnotations.Schema;
using MuSync.Core.Entities.Music.Artists;

namespace MuSync.Core.Entities.Music.Discographies;

[Table("Tidal_Discographies")]
public sealed class TidalDiscography
{
    public int Id { get; set; }
    public int DiscographyId { get; set; }
    public MusicDiscography Discography { get; set; } = null!;
    public int TidalArtistId { get; set; }
    public TidalArtist TidalArtist { get; set; } = null!;
    public bool IsChecked { get; set; }
    public bool? IsUpdated { get; set; }
}
