using System.Globalization;
using MuSync.Core.Entities.Music.Releases;
using MuSync.Core.Enums;
using MuSync.Integrations.Tidal.Models.Api;
using MuSync.Shared.Extensions;

namespace MuSync.Integrations.Tidal.Models.Music;

public sealed class TidalMusicRelease
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? ReleaseTypeRaw { get; set; }
    public List<string> Availability { get; set; } = [];
    public string Artists { get; set; } = string.Empty;
    public List<string> ArtistIds { get; set; } = [];
    public DateOnly? ReleaseDate { get; set; }
    public string? Barcode { get; set; }
    public int? NumberOfTracks { get; set; }
    public int? DurationSeconds { get; set; }
    public DateTimeOffset? AddedAt { get; set; }

    public MusicReleaseType? ReleaseType => ReleaseTypeRaw?.ToUpperInvariant() switch
    {
        "ALBUM" => MusicReleaseType.Album,
        "EP" => MusicReleaseType.Ep,
        "SINGLE" => MusicReleaseType.Single,
        _ => null,
    };

    public bool IsRecognizedCompilation =>
        ReleaseTypeRaw is not null && ReleaseTypeRaw.Contains("COMPILATION", StringComparison.OrdinalIgnoreCase);

    public bool IsStreamable => Availability.Contains("STREAM", StringComparer.OrdinalIgnoreCase);

    public TidalRelease ToNewRow() => ApplyTo(new TidalRelease
    {
        TidalId = Id,
        Release = new MusicRelease(),
    });

    public TidalRelease ApplyTo(TidalRelease row)
    {
        row.TidalArtists = string.Join(TidalRelease.ArtistIdSeparator, ArtistIds);
        row.Barcode = Barcode;
        row.AddedAt = AddedAt?.UtcDateTime;

        row.Release.Title = Title;
        row.Release.Artists = Artists;
        row.Release.ReleaseType = ReleaseType;
        row.Release.ReleaseDate = ReleaseDate;
        row.Release.NumberOfTracks = NumberOfTracks;
        row.Release.DurationSeconds = DurationSeconds;

        return row;
    }

    public static TidalMusicRelease Create(TidalRelease row) => new()
    {
        Id = row.TidalId,
        Title = row.Release.Title,
        ReleaseTypeRaw = row.Release.ReleaseType?.ToString().ToUpperInvariant(),
        ReleaseDate = row.Release.ReleaseDate,
        ArtistIds = [.. row.TidalArtists.Split(TidalRelease.ArtistIdSeparator)],
    };

    public static TidalMusicRelease Create(TidalApiResource resource) => new()
    {
        Id = resource.Id,
        Title = resource.GetString("title") ?? $"(release {resource.Id})",
        ReleaseTypeRaw = resource.GetString("type"),
        ReleaseDate = DateOnly.TryParse(resource.GetString("releaseDate"), CultureInfo.InvariantCulture, out var releaseDate)
            ? releaseDate
            : null,
        Availability = resource.GetStrings("availability"),
    };

    public static TidalMusicRelease Create(
        TidalApiResource identifier,
        TidalApiResource resource,
        Dictionary<string, TidalApiResource> included)
    {
        var release = Create(resource);

        release.Artists = string.Join(", ", TidalApiResource.GetRelatedResources(resource, "artists", included)
            .Select(artist => artist.GetString("name"))
            .OfType<string>());
        release.ArtistIds = [.. resource.RelatedIdentifiers("artists").Select(artist => artist.Id)];
        release.Barcode = resource.GetString("barcodeId");
        release.NumberOfTracks = resource.GetInt32("numberOfItems");
        release.DurationSeconds = resource.GetString("duration").ToDurationSeconds();
        release.AddedAt = identifier.GetMetaDateTimeOffset("addedAt");

        return release;
    }

    public override string ToString() => $"{ReleaseDate,-10:O}  {ReleaseTypeRaw,-6}  {Title}";
}