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
/// backup's baseline. Nothing here touches MuSync-Cache.
/// </summary>
public sealed class DatabaseFundamentalsTests(TemporaryDataFixture fixture) : IClassFixture<TemporaryDataFixture>
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_database_is_created_in_the_fixture_directory_and_nowhere_else()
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
    public async Task Every_table_of_the_model_exists_and_carries_the_prefix_of_its_layer()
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
    public async Task A_timestamp_written_as_UTC_comes_back_as_UTC()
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
    public async Task Deleting_a_general_row_takes_its_integration_row_with_it()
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
    public async Task The_log_service_opens_and_closes_a_session_row()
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
    public async Task The_playlist_backup_writes_a_baseline_and_nothing_for_an_unchanged_library()
    {
        var database = fixture.CreateDatabase();
        var writer = new TidalPlaylistsWriter(database.Service, NullLogger.Instance);
        await writer.EnsureReadyAsync(Token);

        var first = await writer.WriteAsync(Library(), Token);
        var second = await writer.WriteAsync(Library(), Token);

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
    public async Task A_combined_build_Tidal_refused_as_a_whole_records_nothing()
    {
        var database = fixture.CreateDatabase();
        var writer = new TidalPlaylistsWriter(database.Service, NullLogger.Instance);
        var synchronization = await writer.WriteAsync(Library(), Token);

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
