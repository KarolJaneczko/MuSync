namespace MuSync.Integrations.Tidal.Models.Music;

public sealed record TidalMusicPlaylistWithSongs(TidalMusicPlaylist Playlist, TidalMusicSong[] Songs, bool SongsRead);
