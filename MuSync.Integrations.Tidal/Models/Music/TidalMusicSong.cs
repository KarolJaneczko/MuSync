using System.Diagnostics.CodeAnalysis;
using MuSync.Core.Entities.Music.Songs;
using MuSync.Integrations.Tidal.Constants;

namespace MuSync.Integrations.Tidal.Models.Music;

[SuppressMessage("ReSharper", "MemberCanBePrivate.Global")]
[SuppressMessage("ReSharper", "UnusedAutoPropertyAccessor.Global")]
public sealed class TidalMusicSong
{
    public int Position { get; set; }

    public string Id { get; set; } = string.Empty;

    public string Type { get; set; } = TidalConstants.ResourceTypes.Tracks;

    public string? Title { get; set; }

    public string? Version { get; set; }

    public string Artists { get; set; } = string.Empty;

    public string? Album { get; set; }

    public int? DurationSeconds { get; set; }

    public double? Bpm { get; set; }

    public string? Key { get; set; }

    public string? KeyScale { get; set; }

    public string? Isrc { get; set; }

    public bool? Explicit { get; set; }

    public double? Popularity { get; set; }

    public List<string> MediaTags { get; set; } = [];

    public string? Copyright { get; set; }

    public string? Url { get; set; }

    public DateTimeOffset? AddedAt { get; set; }

    public bool IsUnplayable => string.IsNullOrWhiteSpace(Title);

    public TidalSong ToNewRow() => ApplyTo(new TidalSong
    {
        TidalId = Id,
        ResourceType = Type,
        Song = new MusicSong { Title = $"(song {Id})" },
    });

    /// <remarks>
    /// An item without a title carries no metadata at all, so it overwrites nothing. Artists and album come from a
    /// second request that fails on its own, so an empty value never replaces a stored one.
    /// </remarks>
    public TidalSong ApplyTo(TidalSong row)
    {
        if (IsUnplayable)
        {
            return row;
        }

        row.Song.Title = Title!;
        row.Song.DurationSeconds = DurationSeconds;

        if (!string.IsNullOrWhiteSpace(Artists))
        {
            row.Song.Artists = Artists;
        }

        if (!string.IsNullOrWhiteSpace(Album))
        {
            row.Song.Album = Album;
        }

        row.Version = Version;
        row.Isrc = Isrc;
        row.Explicit = Explicit;
        row.Bpm = Bpm;
        row.Key = Key;
        row.KeyScale = KeyScale;
        row.MediaTags = MediaTags.Count > 0 ? string.Join(", ", MediaTags) : null;
        row.Copyright = Copyright;
        row.Popularity = Popularity;
        row.Url = Url;
        return row;
    }
}
