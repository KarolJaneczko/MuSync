using System.ComponentModel.DataAnnotations.Schema;

namespace MuSync.Core.Entities.Music.Playlists;

[Table("Music_Playlists")]
public sealed class MusicPlaylist
{
    public int Id { get; init; }
    public string Name { get; set; } = string.Empty;
}
