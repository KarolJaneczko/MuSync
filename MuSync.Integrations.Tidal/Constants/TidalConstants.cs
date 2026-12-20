namespace MuSync.Integrations.Tidal.Constants;

public static class TidalConstants
{
    public const string ApiBaseUrl = "https://openapi.tidal.com/v2";
    public const string ApiMediaType = "application/vnd.api+json";
    public const string AuthHttpClientName = "TidalAuth";
    public const string HttpClientName = "Tidal";

    public static class ApiPaths
    {
        public const string Albums = "/albums";
        public const string ArtistAlbumsFormat = "/artists/{0}/relationships/albums";
        public const string CollectionAlbums = "/userCollectionAlbums/me/relationships/items";
        public const string CollectionArtists = "/userCollectionArtists/me/relationships/items";
        public const string CollectionPlaylists = "/userCollectionPlaylists/me/relationships/items";
        public const string Playlists = "/playlists";
        public const string PlaylistFormat = "/playlists/{0}";
        public const string PlaylistItemsFormat = "/playlists/{0}/relationships/items";
        public const string Tracks = "/tracks";
    }

    public static class AttributeValues
    {
        public const string Unknown = "UNKNOWN";
        public const string Unlisted = "UNLISTED";
    }

    public static class Auth
    {
        public const string AuthorizeUrl = "https://login.tidal.com/authorize";
        public const string TokenUrl = "https://auth.tidal.com/v1/oauth2/token";
    }

    public static class GeneratedPlaylists
    {
        public const string CombinedName = "MuSync-All";
        public static IReadOnlyCollection<string> GetGeneratedPlaylistNames() => [CombinedName];
    }

    public static class Limits
    {
        public const int CollectionRemovalChunkSize = 20;
        public const int IdFilterChunkSize = 20;
        public const int MaxPages = 500;
        public const int MaxRequestAttempts = 4;
        public const int PlaylistItemsChunkSize = 50;
    }

    public static class ResourceTypes
    {
        public const string Albums = "albums";
        public const string Artists = "artists";
        public const string Playlists = "playlists";
        public const string Tracks = "tracks";
        public const string Videos = "videos";
    }

    public static class Scopes
    {
        public const string CollectionWrite = "collection.write";
    }

    public static class SkipReasons
    {
        public const string NotFound = "NOT_FOUND";
    }
}