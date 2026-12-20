using Microsoft.Extensions.Logging;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Clients;
using MuSync.Integrations.Tidal.Exceptions;
using MuSync.Integrations.Tidal.Models.Api;
using MuSync.Integrations.Tidal.Models.Music;
using MuSync.Shared.Extensions;

namespace MuSync.Integrations.Tidal.Services.Playlists;

public sealed class TidalLibraryReader(
    TidalApiClient client,
    ILogger logger,
    IReadOnlySet<string> ignoredPlaylists,
    bool diagnosticMode)
{
    private readonly Dictionary<string, TrackDetails> _trackDetailsCache = new(StringComparer.Ordinal);

    public async Task<TidalLibrary> FetchLibraryAsync(CancellationToken cancellationToken)
    {
        var library = new TidalLibrary();

        logger.LogInformation("Fetching playlists...");

        var playlists = await FetchPlaylistsAsync(library.IgnoredPlaylistIds, cancellationToken).ConfigureAwait(false);

        var index = 0;
        foreach (var playlist in playlists)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogInformation("[{Index}/{PlaylistCount}] {PlaylistName}", ++index, playlists.Count, playlist.Name);

            var (songs, songsRead) = await FetchPlaylistSongsAsync(playlist.Id, cancellationToken)
                .ConfigureAwait(false);

            if (diagnosticMode)
            {
                LogUnplayableSongs(playlist, songs);
            }

            library.Playlists.Add(new TidalMusicPlaylistWithSongs(playlist, songs, songsRead));
        }

        return library;
    }

    private async Task<List<TidalMusicPlaylist>> FetchPlaylistsAsync(
        HashSet<string> ignoredPlaylistIds,
        CancellationToken cancellationToken)
    {
        var playlists = new List<TidalMusicPlaylist>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        const string path = $"{TidalConstants.ApiPaths.CollectionPlaylists}?include=items";

        await foreach (var page in client.GetAllPagesAsync(path, cancellationToken).ConfigureAwait(false))
        {
            var included = page.IncludedByKey();

            foreach (var identifier in page.Data.Where(identifier =>
                         identifier.Type == TidalConstants.ResourceTypes.Playlists && seen.Add(identifier.Id)))
            {
                var resource = included.GetValueOrDefault(identifier.SelfKey);
                var playlist = MapPlaylist(identifier.Id, resource, identifier.GetMetaDateTimeOffset("addedAt"));

                if (ignoredPlaylists.Contains(playlist.Name))
                {
                    logger.LogInformation("Skipping the ignored playlist {PlaylistName}", playlist.Name);
                    ignoredPlaylistIds.Add(playlist.Id);
                    continue;
                }

                playlists.Add(playlist);
            }
        }

        return playlists;
    }

    private async Task<(TidalMusicSong[] Songs, bool Read)> FetchPlaylistSongsAsync(
        string playlistId,
        CancellationToken cancellationToken)
    {
        var tracks = new List<TidalMusicSong>();
        var path = $"{TidalApiQuery.Path(TidalConstants.ApiPaths.PlaylistItemsFormat, playlistId)}?include=items";

        try
        {
            await foreach (var page in client.GetAllPagesAsync(path, cancellationToken).ConfigureAwait(false))
            {
                var included = page.IncludedByKey();

                foreach (var identifier in page.Data)
                {
                    if (identifier.Type is not (TidalConstants.ResourceTypes.Tracks or TidalConstants.ResourceTypes.Videos))
                    {
                        continue;
                    }

                    var resource = included.GetValueOrDefault(identifier.SelfKey);
                    tracks.Add(MapTrack(tracks.Count + 1, identifier, resource));
                }
            }
        }
        catch (TidalApiException ex)
        {
            var warning = $"Cannot read the tracks of playlist {playlistId}: {ex.Message}";

            logger.LogWarning("{Warning}", warning);

            return ([.. tracks], false);
        }

        await EnrichWithArtistsAndAlbumsAsync(tracks, cancellationToken).ConfigureAwait(false);
        return ([.. tracks], true);
    }

    private async Task EnrichWithArtistsAndAlbumsAsync(
        List<TidalMusicSong> tracks,
        CancellationToken cancellationToken)
    {
        var missing = tracks
            .Where(track => track.Type == TidalConstants.ResourceTypes.Tracks && !_trackDetailsCache.ContainsKey(track.Id))
            .Select(track => track.Id)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        foreach (var chunk in missing.Chunk(TidalConstants.Limits.IdFilterChunkSize))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var query = TidalApiQuery.IdFilter(chunk);
            var path = $"{TidalConstants.ApiPaths.Tracks}?{query}&include=artists,albums";

            try
            {
                var page = await client.GetAsync(path, cancellationToken).ConfigureAwait(false);
                var included = page.IncludedByKey();

                foreach (var resource in page.Data)
                {
                    var artists = TidalApiResource.GetRelatedResources(resource, "artists", included)
                        .Select(artist => artist.GetString("name"))
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .Select(name => name!)
                        .ToList();

                    var album = TidalApiResource.GetRelatedResources(resource, "albums", included)
                        .Select(item => item.GetString("title"))
                        .FirstOrDefault(title => !string.IsNullOrWhiteSpace(title));

                    _trackDetailsCache[resource.Id] = new TrackDetails(artists, album);
                }
            }
            catch (TidalApiException ex)
            {
                var warning = $"Cannot read the artists of {chunk.Length} tracks: {ex.Message}";

                logger.LogWarning("{Warning}", warning);
            }
        }

        foreach (var track in tracks)
        {
            if (track.Type != TidalConstants.ResourceTypes.Tracks || !_trackDetailsCache.TryGetValue(track.Id, out var details))
            {
                continue;
            }

            track.Artists = string.Join(", ", details.Artists);
            track.Album = details.Album;
        }
    }

    private void LogUnplayableSongs(TidalMusicPlaylist playlist, TidalMusicSong[] tracks)
    {
        var unplayable = tracks.Where(track => track.IsUnplayable).ToList();

        if (unplayable.Count > 0)
        {
            logger.LogInformation(
                "[diagnostics] {PlaylistName}: {UnplayableCount} of {TrackCount} items look unplayable",
                playlist.Name,
                unplayable.Count,
                tracks.Length);
        }

        foreach (var track in unplayable)
        {
            logger.LogInformation(
                "[diagnostics]   #{Position} {Type}/{TrackId} \"{Title}\" - the playlist response carried no metadata for it",
                track.Position,
                track.Type,
                track.Id,
                track.Title ?? "(no title)");
        }
    }

    private static TidalMusicPlaylist MapPlaylist(string id, TidalApiResource? resource, DateTimeOffset? addedAt)
    {
        return new TidalMusicPlaylist
        {
            Id = id,
            Name = resource?.GetString("name") ?? $"(playlist {id})",
            Description = NullIfBlank(resource?.GetString("description")),
            PlaylistType = resource?.GetString("playlistType"),
            AccessType = resource?.GetString("accessType"),
            NumberOfItems = resource?.GetInt32("numberOfItems"),
            DurationSeconds = resource?.GetString("duration").ToDurationSeconds(),
            CreatedAt = resource?.GetDateTimeOffset("createdAt"),
            LastModifiedAt = resource?.GetDateTimeOffset("lastModifiedAt"),
            AddedAt = addedAt,
            Url = resource?.GetFirstExternalLink() ?? $"https://tidal.com/playlist/{id}",
            HasDetails = resource is not null,
        };
    }

    private static TidalMusicSong MapTrack(int position, TidalApiResource identifier, TidalApiResource? resource)
    {
        return new TidalMusicSong
        {
            Position = position,
            Id = identifier.Id,
            Type = identifier.Type,
            Title = resource?.GetString("title"),
            Version = resource?.GetString("version"),
            DurationSeconds = resource?.GetString("duration").ToDurationSeconds(),
            Bpm = resource?.GetDouble("bpm"),
            Key = WithoutUnknown(resource?.GetString("key")),
            KeyScale = WithoutUnknown(resource?.GetString("keyScale")),
            Isrc = resource?.GetString("isrc"),
            Explicit = resource?.GetBoolean("explicit"),
            Popularity = resource?.GetDouble("popularity"),
            MediaTags = resource?.GetStrings("mediaTags") ?? [],
            Copyright = resource?.GetNestedString("copyright", "text"),
            Url = resource?.GetFirstExternalLink()
                  ?? $"https://tidal.com/{(identifier.Type == TidalConstants.ResourceTypes.Videos ? "video" : "track")}/{identifier.Id}",
            AddedAt = identifier.GetMetaDateTimeOffset("addedAt"),
        };
    }

    private static string? WithoutUnknown(string? value) =>
        value is null or TidalConstants.AttributeValues.Unknown ? null : value;

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value;

    private sealed record TrackDetails(List<string> Artists, string? Album);
}