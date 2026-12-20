namespace MuSync.Integrations.Tidal.Models.Music;

/// <param name="BuiltPlaylistId">The Tidal id of the playlist that was built and kept; null when Tidal accepted none of the items and the previous one stayed.</param>
/// <param name="DeletedPlaylistIds">The earlier playlists of that name that were deleted; empty when the previous one stayed.</param>
/// <param name="Placed">The items Tidal accepted, in the order they were sent; empty when <paramref name="BuiltPlaylistId"/> is null.</param>
/// <param name="Skipped">The items left out with the reason, unplayable ones first.</param>
public sealed record TidalCombinedPlaylistResult(
    string? BuiltPlaylistId,
    IReadOnlyList<string> DeletedPlaylistIds,
    IReadOnlyList<(string Type, string Id)> Placed,
    IReadOnlyList<(string Type, string Id, string Reason)> Skipped);
