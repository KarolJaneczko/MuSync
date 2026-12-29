using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MuSync.Core.Entities.Music.Artists;
using MuSync.Core.Entities.Music.Sessions;
using MuSync.Core.Enums;
using MuSync.Core.Services;
using MuSync.Integrations.Tidal.Constants;
using MuSync.Integrations.Tidal.Models.Music;
using MuSync.Integrations.Tidal.Services.Playlists;
using MuSync.Shared.Logging;
using MuSync.Tests.Fixtures;
using Xunit;

namespace MuSync.Tests;

/// <summary>
/// The ground the rest of the app stands on, each test against a database file of its own in a temporary directory:
/// where the file goes, the schema and its prefixes, UTC timestamps, the cascade, the session log, and the playlist
/// backup's baseline and summary. Nothing here touches MuSync-Cache.
/// </summary>
public sealed class DatabaseFundamentalsTests(TemporaryDataFixture fixture) : IClassFixture<TemporaryDataFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_Database_Is_Created_In_The_Fixture_Directory_And_Nowhere_Else()
    {
        var database = fixture.CreateDatabase();

        await using (var context = await database.Service.OpenAsync(Token))
        {
            Assert.True(await context.Database.CanConnectAsync(Token));
        }

        Assert.True(File.Exists(database.FilePath));
        Assert.StartsWith(fixture.Root, database.FilePath, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("MuSync-Cache", database.FilePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Every_Table_Of_The_Model_Exists_And_Carries_The_Prefix_Of_Its_Layer()
    {
        var database = fixture.CreateDatabase();
        await using var context = await database.Service.OpenAsync(Token);

        var expected = context.Model.GetEntityTypes()
            .Select(entity => entity.GetTableName()!)
            .Order(StringComparer.Ordinal)
            .ToList();
        var actual = await context.Database
            .SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name")
            .ToListAsync(Token);

        Assert.Equal(expected, actual);
        Assert.All(actual, table => Assert.Matches("^(Music|App|Tidal)_", table));
    }

    [Fact]
    public async Task A_Timestamp_Written_As_UTC_Comes_Back_As_UTC()
    {
        var database = fixture.CreateDatabase();
        var startedAt = new DateTime(2026, 12, 12, 15, 30, 45, DateTimeKind.Utc);
        int id;

        await using (var context = await database.Service.OpenAsync(Token))
        {
            var session = new MusicSession { StartedAt = startedAt };
            context.MusicSessions.Add(session);
            await context.SaveChangesAsync(Token);
            id = session.Id;
        }

        await using (var context = await database.Service.OpenAsync(Token))
        {
            var stored = await context.MusicSessions.SingleAsync(row => row.Id == id, Token);

            Assert.Equal(DateTimeKind.Utc, stored.StartedAt.Kind);
            Assert.Equal(startedAt, stored.StartedAt);
        }
    }

    [Fact]
    public async Task Deleting_A_General_Row_Takes_Its_Integration_Row_With_It()
    {
        var database = fixture.CreateDatabase();
        await using var context = await database.Service.OpenAsync(Token);

        context.TidalArtists.Add(new TidalArtist { Artist = new MusicArtist { Name = "Band" }, TidalId = "1" });
        await context.SaveChangesAsync(Token);

        // ExecuteDelete runs in SQLite, so what removes the Tidal row is the schema's ON DELETE CASCADE, not EF.
        await context.MusicArtists.ExecuteDeleteAsync(Token);

        Assert.Equal(0, await context.TidalArtists.CountAsync(Token));
    }

    [Fact]
    public async Task The_Log_Service_Opens_And_Closes_A_Session_Row()
    {
        var database = fixture.CreateDatabase();

        using (var log = new LogService(new AppLoggerProvider(), database.Service, NullLogger<LogService>.Instance))
        {
            var session = await log.BeginSessionAsync("Tests", Token);

            Assert.NotNull(session);
            await session.DisposeAsync();
        }

        await using var context = await database.Service.OpenAsync(Token);
        var row = await context.MusicSessions.SingleAsync(Token);

        Assert.NotNull(row.FinishedAt);
        Assert.True(row.FinishedAt >= row.StartedAt);
    }

    [Fact]
    public async Task The_Playlist_Backup_Writes_A_Baseline_And_Nothing_For_An_Unchanged_Library()
    {
        var database = fixture.CreateDatabase();
        var writer = new TidalPlaylistsWriter(database.Service, NullLogger.Instance);
        await writer.EnsureReadyAsync(Token);

        var (first, _) = await writer.WriteAsync(Library(), Token);
        var (second, _) = await writer.WriteAsync(Library(), Token);

        await using var context = await database.Service.OpenAsync(Token);
        var changes = await context.MusicHistories.AsNoTracking().ToListAsync(Token);
        var tidalRows = await context.TidalHistories.AsNoTracking().Select(row => row.HistoryId).ToListAsync(Token);

        Assert.NotEqual(first, second);
        Assert.Equal(2, await context.Synchronizations.CountAsync(Token));
        Assert.All(changes, change => Assert.Equal(first, change.SynchronizationId));
        Assert.Equal(1, changes.Count(change => change.Type == MusicHistoryType.PlaylistAdded));
        Assert.Equal(2, changes.Count(change => change.Type == MusicHistoryType.SongAdded));
        Assert.Equal(changes.Select(change => change.Id).Order(), tidalRows.Order());
    }

    [Fact]
    public async Task The_Playlist_Summary_Lists_The_Songs_That_Left_And_Joined()
    {
        var database = fixture.CreateDatabase();
        var writer = new TidalPlaylistsWriter(database.Service, NullLogger.Instance);

        Assert.Equal(["  Playlist: new, 2 songs"], (await SummaryAsync(writer, Library()))[1..]);
        Assert.Empty((await SummaryAsync(writer, Library()))[1..]);

        var changed = Library();
        changed.Playlists[0] = changed.Playlists[0] with { Songs = [Song("t2", "Second"), Song("t3", "Third"), Song("t4", "Fourth")] };

        Assert.Equal(
            [
                "1 listed, 0 new, 1 modified, 0 deleted; songs: 2 added, 1 removed (synchronization 3)",
                "  Playlist: 2 -> 3 songs",
                "    - Artist - First",
                "    + Artist - Third",
                "    + Artist - Fourth",
            ],
            await SummaryAsync(writer, changed));

        var replaced = Library();
        replaced.Playlists[0] = replaced.Playlists[0] with { Playlist = new TidalMusicPlaylist { Id = "p2", Name = "Other" } };

        Assert.Equal(["  Other: new, 2 songs", "  Playlist: deleted"], (await SummaryAsync(writer, replaced))[1..]);
    }

    [Fact]
    public async Task A_Combined_Build_Tidal_Refused_As_A_Whole_Records_Nothing()
    {
        var database = fixture.CreateDatabase();
        var writer = new TidalPlaylistsWriter(database.Service, NullLogger.Instance);
        var (synchronization, _) = await writer.WriteAsync(Library(), Token);

        int before;
        await using (var context = await database.Service.OpenAsync(Token))
        {
            before = await context.MusicHistories.CountAsync(Token);
        }

        await writer.WriteCombinedAsync(
            synchronization,
            new TidalCombinedPlaylistResult(null, [], [], [(TidalConstants.ResourceTypes.Tracks, "t1", "the batch was refused")]),
            Token);

        await using (var context = await database.Service.OpenAsync(Token))
        {
            Assert.Equal(before, await context.MusicHistories.CountAsync(Token));
            Assert.False(await context.MusicPlaylists.AnyAsync(
                row => row.Name == TidalConstants.GeneratedPlaylists.CombinedName,
                Token));
        }
    }

    private static async Task<string[]> SummaryAsync(TidalPlaylistsWriter writer, TidalLibrary library) =>
        (await writer.WriteAsync(library, Token)).Summary.Split(Environment.NewLine);

    private static TidalLibrary Library() => new()
    {
        FetchedAt = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
        Playlists =
        [
            new TidalMusicPlaylistWithSongs(
                new TidalMusicPlaylist { Id = "p1", Name = "Playlist", AccessType = "PUBLIC", HasDetails = true },
                [Song("t1", "First"), Song("t2", "Second")],
                SongsRead: true),
        ],
    };

    private static TidalMusicSong Song(string id, string title) => new() { Id = id, Title = title, Artists = "Artist" };
}
