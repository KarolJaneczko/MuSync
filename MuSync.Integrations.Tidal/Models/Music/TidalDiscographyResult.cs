namespace MuSync.Integrations.Tidal.Models.Music;

/// <param name="Missing">The releases Tidal has and the database does not, the newest first.</param>
/// <param name="Unavailable">The releases the database has and Tidal does not offer any more, the newest first.</param>
public sealed record TidalDiscographyResult(
    int TidalDiscographyId,
    string Artist,
    IReadOnlyList<TidalMusicRelease> Missing,
    IReadOnlyList<TidalMusicRelease> Unavailable);
