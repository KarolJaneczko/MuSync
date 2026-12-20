using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Playlists;

[Table("Music_Playlists")]
public sealed class MusicPlaylist
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}
