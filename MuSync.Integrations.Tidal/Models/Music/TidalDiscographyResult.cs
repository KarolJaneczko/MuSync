namespace MuSync.Integrations.Tidal.Models.Music;

/// <param name="Missing">The releases Tidal has and the database does not, the newest first.</param>
public sealed record TidalDiscographyResult(
    int TidalDiscographyId,
    string Artist,
    IReadOnlyList<TidalMusicRelease> Missing);
