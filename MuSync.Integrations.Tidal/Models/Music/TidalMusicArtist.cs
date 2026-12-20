using System.Diagnostics.CodeAnalysis;
using MuSync.Core.Entities.Music.Artists;
using MuSync.Integrations.Tidal.Models.Api;

namespace MuSync.Integrations.Tidal.Models.Music;

[SuppressMessage("ReSharper", "MemberCanBePrivate.Global")]
[SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global")]
public sealed class TidalMusicArtist
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public double? Popularity { get; set; }

    public int? NumberOfFollowers { get; set; }

    public List<string> Roles { get; set; } = [];

    public string? ImageUrl { get; set; }

    public string? Url { get; set; }

    public DateTimeOffset? AddedAt { get; set; }

    public bool HasDetails { get; set; }

    public TidalArtist ToNewRow() => ApplyTo(new TidalArtist
    {
        TidalId = Id,
        Artist = new MusicArtist { Name = Name },
    });

    public TidalArtist ApplyTo(TidalArtist row)
    {
        row.NumberOfFollowers = NumberOfFollowers;
        row.Roles = Roles.Count > 0 ? string.Join(", ", Roles) : null;
        row.ImageUrl = ImageUrl;
        row.Url = Url;
        row.FollowedAt = AddedAt?.UtcDateTime;
        return row;
    }

    public static TidalMusicArtist Create(
        TidalApiResource identifier,
        TidalApiResource? resource,
        Dictionary<string, TidalApiResource> included)
    {
        return new TidalMusicArtist
        {
            Id = identifier.Id,
            Name = resource?.GetString("name") ?? $"(artist {identifier.Id})",
            Popularity = resource?.GetDouble("popularity"),
            NumberOfFollowers = resource?.GetInt32("numberOfFollowers"),
            Roles = [.. TidalApiResource.GetRelatedResources(resource, "roles", included).Select(role => role.GetString("name")).OfType<string>()],
            ImageUrl = TidalApiResource.GetRelatedResources(resource, "profileArt", included)
                .Select(artwork => artwork.GetLargestImageHref())
                .FirstOrDefault(href => !string.IsNullOrWhiteSpace(href)),
            Url = $"https://tidal.com/browse/artist/{identifier.Id}",
            AddedAt = identifier.GetMetaDateTimeOffset("addedAt"),
            HasDetails = resource is not null,
        };
    }
}